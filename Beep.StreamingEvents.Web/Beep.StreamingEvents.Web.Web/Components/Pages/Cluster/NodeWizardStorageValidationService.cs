using System.Globalization;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

internal sealed record NodeWizardStorageCheckResult(
    IReadOnlyList<NodeWizardProbeCheck> Checks,
    DateTimeOffset CheckedAt)
{
    public static NodeWizardStorageCheckResult Empty { get; } = new(Array.Empty<NodeWizardProbeCheck>(), DateTimeOffset.MinValue);

    public bool HasErrors => Checks.Any(check => check.Severity == NodeWizardValidationSeverity.Error);
}

internal sealed record NodeWizardFileStorageProbeResult(
    bool DirectoryExists,
    bool ParentExists,
    bool CanWrite,
    long? AvailableFreeBytes,
    string? WriteErrorMessage = null,
    string? DiskErrorMessage = null);

internal interface INodeWizardFileStorageProbe
{
    Task<NodeWizardFileStorageProbeResult> ProbeAsync(string fullPath, CancellationToken ct);
}

internal sealed class NodeWizardStorageValidationService
{
    internal const long MinimumRecommendedFreeBytes = 1L * 1024 * 1024 * 1024;

    private readonly INodeWizardFileStorageProbe _fileStorageProbe;

    public NodeWizardStorageValidationService()
        : this(new NodeWizardFileStorageProbe())
    {
    }

    internal NodeWizardStorageValidationService(INodeWizardFileStorageProbe fileStorageProbe)
    {
        _fileStorageProbe = fileStorageProbe;
    }

    public async Task<NodeWizardStorageCheckResult> RunChecksAsync(
        NodeWizardDraft draft,
        IReadOnlyList<NodeSummaryDto> existingNodes,
        CancellationToken ct = default)
    {
        var checks = new List<NodeWizardProbeCheck>();
        var provider = draft.StorageProvider?.Trim();

        if (string.IsNullOrWhiteSpace(provider))
            return NodeWizardStorageCheckResult.Empty;

        if (string.Equals(provider, "memory", StringComparison.OrdinalIgnoreCase))
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-memory",
                "Storage validation",
                NodeWizardValidationSeverity.Info,
                "The in-memory provider does not require disk write or capacity validation."));

            return new NodeWizardStorageCheckResult(checks, DateTimeOffset.UtcNow);
        }

        if (!string.Equals(provider, "file", StringComparison.OrdinalIgnoreCase))
        {
            checks.Add(new NodeWizardProbeCheck(
                $"storage-{provider.ToLowerInvariant()}",
                "Storage validation",
                NodeWizardValidationSeverity.Info,
                $"Deep storage validation for the '{provider}' provider is not implemented yet; the wizard currently validates only required inputs for this provider."));

            return new NodeWizardStorageCheckResult(checks, DateTimeOffset.UtcNow);
        }

        if (string.IsNullOrWhiteSpace(draft.FileDataDir))
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-path",
                "Storage path",
                NodeWizardValidationSeverity.Error,
                "Enter a data directory for the file storage provider."));

            return new NodeWizardStorageCheckResult(checks, DateTimeOffset.UtcNow);
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(draft.FileDataDir.Trim());
        }
        catch (Exception ex)
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-path",
                "Storage path",
                NodeWizardValidationSeverity.Error,
                $"Data directory path is invalid. {ex.Message}"));

            return new NodeWizardStorageCheckResult(checks, DateTimeOffset.UtcNow);
        }

        var probe = await _fileStorageProbe.ProbeAsync(fullPath, ct).ConfigureAwait(false);

        if (!probe.DirectoryExists && !probe.ParentExists)
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-path",
                "Storage path",
                NodeWizardValidationSeverity.Error,
                "Directory does not exist and its parent directory is unavailable for creation."));
        }
        else
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-path",
                "Storage path",
                NodeWizardValidationSeverity.Info,
                $"Storage path '{fullPath}' {(probe.DirectoryExists ? "already exists" : "can be created from its parent directory")}.") );
        }

        if (probe.AvailableFreeBytes.HasValue)
        {
            if (probe.AvailableFreeBytes.Value < MinimumRecommendedFreeBytes)
            {
                checks.Add(new NodeWizardProbeCheck(
                    "storage-disk",
                    "Disk space",
                    NodeWizardValidationSeverity.Error,
                    $"Insufficient disk space. Minimum 1 GB required, available {FormatBytes(probe.AvailableFreeBytes.Value)}."));
            }
            else
            {
                checks.Add(new NodeWizardProbeCheck(
                    "storage-disk",
                    "Disk space",
                    NodeWizardValidationSeverity.Info,
                    $"Available disk space: {FormatBytes(probe.AvailableFreeBytes.Value)}."));
            }
        }
        else if (!string.IsNullOrWhiteSpace(probe.DiskErrorMessage))
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-disk",
                "Disk space",
                NodeWizardValidationSeverity.Warning,
                $"Available disk space could not be determined. {probe.DiskErrorMessage}"));
        }

        if (probe.CanWrite)
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-write",
                "Write permission",
                NodeWizardValidationSeverity.Info,
                "Write probe succeeded for the selected storage location."));
        }
        else
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-write",
                "Write permission",
                NodeWizardValidationSeverity.Error,
                $"Write probe failed for the selected storage location. {probe.WriteErrorMessage}"));
        }

        if (existingNodes.Count > 0 && !IsSharedPath(fullPath))
        {
            checks.Add(new NodeWizardProbeCheck(
                "storage-shared-path",
                "Shared path guidance",
                NodeWizardValidationSeverity.Warning,
                "This file-backed path is local to the current machine. Multi-node clusters usually need a shared or replicated storage strategy."));
        }

        return new NodeWizardStorageCheckResult(checks, DateTimeOffset.UtcNow);
    }

    private static bool IsSharedPath(string fullPath)
        => fullPath.StartsWith("\\\\", StringComparison.Ordinal)
            || fullPath.StartsWith("//", StringComparison.Ordinal);

    private static string FormatBytes(long value)
    {
        var gib = value / 1024d / 1024d / 1024d;
        return gib >= 1d
            ? string.Create(CultureInfo.InvariantCulture, $"{gib:F2} GiB")
            : string.Create(CultureInfo.InvariantCulture, $"{value / 1024d / 1024d:F0} MiB");
    }

    private sealed class NodeWizardFileStorageProbe : INodeWizardFileStorageProbe
    {
        public async Task<NodeWizardFileStorageProbeResult> ProbeAsync(string fullPath, CancellationToken ct)
        {
            var directoryExists = Directory.Exists(fullPath);
            var parent = Directory.GetParent(fullPath);
            var parentExists = parent?.Exists == true;
            var targetDirectory = directoryExists ? fullPath : parent?.FullName;

            long? availableFreeBytes = null;
            string? diskErrorMessage = null;
            try
            {
                var root = Path.GetPathRoot(fullPath);
                if (!string.IsNullOrWhiteSpace(root))
                {
                    var drive = new DriveInfo(root);
                    availableFreeBytes = drive.AvailableFreeSpace;
                }
            }
            catch (Exception ex)
            {
                diskErrorMessage = ex.Message;
            }

            var canWrite = false;
            string? writeErrorMessage = null;
            if (!string.IsNullOrWhiteSpace(targetDirectory))
            {
                var probeFile = Path.Combine(targetDirectory, $".beep-storage-probe-{Guid.NewGuid():N}.tmp");
                try
                {
                    var stream = new FileStream(
                        probeFile,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.ReadWrite | FileShare.Delete,
                        bufferSize: 1,
                        FileOptions.Asynchronous | FileOptions.DeleteOnClose);

                    await using (stream.ConfigureAwait(false))
                    {
                        await stream.WriteAsync(new byte[] { 0x1 }, ct).ConfigureAwait(false);
                        await stream.FlushAsync(ct).ConfigureAwait(false);
                        canWrite = true;
                    }
                }
                catch (Exception ex)
                {
                    writeErrorMessage = ex.Message;
                }
                finally
                {
                    try
                    {
                        if (File.Exists(probeFile))
                            File.Delete(probeFile);
                    }
                    catch
                    {
                    }
                }
            }

            return new NodeWizardFileStorageProbeResult(
                DirectoryExists: directoryExists,
                ParentExists: parentExists,
                CanWrite: canWrite,
                AvailableFreeBytes: availableFreeBytes,
                WriteErrorMessage: writeErrorMessage,
                DiskErrorMessage: diskErrorMessage);
        }
    }
}