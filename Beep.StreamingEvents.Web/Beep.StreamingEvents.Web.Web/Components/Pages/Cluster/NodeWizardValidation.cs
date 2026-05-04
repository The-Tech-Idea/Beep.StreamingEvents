using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

internal enum NodeWizardValidationSeverity
{
    Info,
    Warning,
    Error,
}

internal sealed record NodeWizardValidationMessage(NodeWizardValidationSeverity Severity, string Message);

internal sealed record NodeWizardValidationResult(IReadOnlyList<NodeWizardValidationMessage> Messages)
{
    public static NodeWizardValidationResult Empty { get; } = new(Array.Empty<NodeWizardValidationMessage>());

    public bool HasErrors => Messages.Any(message => message.Severity == NodeWizardValidationSeverity.Error);

    public static NodeWizardValidationResult Combine(params NodeWizardValidationResult[] results)
        => new(results.SelectMany(static result => result.Messages).ToArray());
}

internal sealed class NodeWizardDraft
{
    public string NodeId { get; set; } = string.Empty;
    public string? ClusterId { get; set; }
    public string Role { get; set; } = "Broker";
    public string Url { get; set; } = string.Empty;
    public int Port { get; set; } = 9091;
    public string? Label { get; set; }
    public string? LeaderUrl { get; set; }
    public string StorageProvider { get; set; } = "file";
    public string FileDataDir { get; set; } = "./beep-data";
    public string StorageConnectionString { get; set; } = string.Empty;
    public string ClusterSeedsText { get; set; } = string.Empty;
    public int ReplicationFactor { get; set; } = 1;

    public IReadOnlyList<string> GetClusterSeeds()
    {
        if (string.IsNullOrWhiteSpace(ClusterSeedsText))
            return Array.Empty<string>();

        return ClusterSeedsText
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public NodeSpec ToNodeSpec()
    {
        var role = NormalizeRequired(Role, "Broker")!;
        var storageProvider = NormalizeRequired(StorageProvider, "memory")!;

        return new NodeSpec
        {
            NodeId = NormalizeRequired(NodeId, string.Empty)!,
            ClusterId = NormalizeOptional(ClusterId),
            Role = role,
            Url = NormalizeRequired(Url, string.Empty)!,
            Port = Port,
            Label = NormalizeOptional(Label),
            LeaderUrl = string.Equals(role, "ControllerBroker", StringComparison.OrdinalIgnoreCase)
                ? null
                : NormalizeOptional(LeaderUrl),
            StorageProvider = storageProvider,
            StorageConfig = NodeConfigPersistence.BuildStorageConfig(storageProvider, FileDataDir, StorageConnectionString),
            ClusterSeeds = GetClusterSeeds().ToArray(),
            ReplicationFactor = Math.Max(1, ReplicationFactor),
        };
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeRequired(string? value, string fallback)
        => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}

internal static class NodeWizardValidation
{
    private static readonly HashSet<string> ValidRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "ControllerBroker",
        "Broker",
        "Observer",
    };

    private static readonly HashSet<string> ConnectionStringProviders = new(StringComparer.OrdinalIgnoreCase)
    {
        "sqlite",
        "litedb",
        "postgres",
        "sqlserver",
        "redis",
    };

    public static NodeWizardValidationResult ValidateType(NodeWizardDraft draft, IReadOnlyList<NodeSummaryDto> existingNodes)
    {
        var messages = new List<NodeWizardValidationMessage>();
        var role = Normalize(draft.Role);

        if (role is null)
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, "Select a node type."));
            return new(messages);
        }

        if (!ValidRoles.Contains(role))
            messages.Add(new(NodeWizardValidationSeverity.Error, $"Role '{role}' is not supported. Allowed values: ControllerBroker, Broker, Observer."));

        var currentControllers = existingNodes.Count(static node => string.Equals(node.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase));
        if (string.Equals(role, "ControllerBroker", StringComparison.OrdinalIgnoreCase) && ((currentControllers + 1) % 2 == 0))
        {
            messages.Add(new(
                NodeWizardValidationSeverity.Warning,
                $"Controllers should be odd-numbered for quorum (current: {currentControllers}, after add: {currentControllers + 1})."));
        }

        var brokersAfterAdd = existingNodes.Count(IsBrokerCapableRole) + (IsBrokerCapableRole(role) ? 1 : 0);
        if (brokersAfterAdd == 0)
            messages.Add(new(NodeWizardValidationSeverity.Warning, "Cluster needs at least one Broker node."));

        return new(messages);
    }

    public static NodeWizardValidationResult ValidateStorage(NodeWizardDraft draft, IReadOnlyList<NodeSummaryDto> existingNodes)
    {
        var messages = new List<NodeWizardValidationMessage>();
        var provider = NormalizeProvider(draft.StorageProvider);

        if (provider is null)
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, "Select a storage provider."));
            return new(messages);
        }

        if (string.Equals(provider, "file", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(draft.FileDataDir))
            {
                messages.Add(new(NodeWizardValidationSeverity.Error, "Enter a data directory for the file storage provider."));
            }
            else
            {
                try
                {
                    var fullPath = Path.GetFullPath(draft.FileDataDir.Trim());
                    if (!Directory.Exists(fullPath))
                    {
                        var parent = Directory.GetParent(fullPath);
                        if (parent is null || !parent.Exists)
                        {
                            messages.Add(new(NodeWizardValidationSeverity.Error, "Directory does not exist and cannot be created."));
                        }
                    }
                }
                catch (Exception)
                {
                    messages.Add(new(NodeWizardValidationSeverity.Error, "Data directory path is invalid."));
                }
            }
        }
        else if (ConnectionStringProviders.Contains(provider)
                 && string.IsNullOrWhiteSpace(draft.StorageConnectionString))
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, "Enter a connection string for the selected storage provider."));
        }

        var existingProviders = existingNodes
            .Select(static node => NormalizeProvider(node.StorageProvider))
            .Where(static providerValue => providerValue is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Cast<string>()
            .ToArray();

        if (existingProviders.Length > 0
            && provider is not null
            && !existingProviders.Contains(provider, StringComparer.OrdinalIgnoreCase))
        {
            messages.Add(new(
                NodeWizardValidationSeverity.Warning,
                $"Existing registered nodes use {string.Join(", ", existingProviders)} storage. Mixed storage providers may need extra validation before production use."));
        }

        return new(messages);
    }

    public static NodeWizardValidationResult ValidateNetwork(NodeWizardDraft draft, IReadOnlyList<NodeSummaryDto> existingNodes)
    {
        var messages = new List<NodeWizardValidationMessage>();
        var normalizedNodeId = Normalize(draft.NodeId);
        var normalizedUrl = Normalize(draft.Url);
        var leaderUrl = Normalize(draft.LeaderUrl);
        var totalNodesAfterAdd = existingNodes.Count + 1;

        if (normalizedNodeId is null)
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, "Node ID is required."));
        }
        else if (existingNodes.Any(node => string.Equals(node.NodeId, normalizedNodeId, StringComparison.OrdinalIgnoreCase)))
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, $"Node ID '{normalizedNodeId}' already exists in the cluster."));
        }

        if (normalizedUrl is null)
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, "Advertised URL is required."));
        }
        else if (!IsValidHttpUrl(normalizedUrl))
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, "Advertised URL must be a valid absolute HTTP or HTTPS URL."));
        }

        if (leaderUrl is not null && !IsValidHttpUrl(leaderUrl))
            messages.Add(new(NodeWizardValidationSeverity.Error, "Leader URL must be a valid absolute HTTP or HTTPS URL."));

        if (draft.Port is < 1024 or > 65535)
            messages.Add(new(NodeWizardValidationSeverity.Error, "Use ports 1024-65535."));

        if (existingNodes.Count > 0 && draft.GetClusterSeeds().Count == 0)
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, "At least one seed node is required to join the current cluster."));
        }

        if (draft.ReplicationFactor < 1)
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, "Replication factor must be at least 1."));
        }
        else if (draft.ReplicationFactor > totalNodesAfterAdd)
        {
            messages.Add(new(NodeWizardValidationSeverity.Error, $"Replication factor cannot exceed total node count after add ({totalNodesAfterAdd})."));
        }

        return new(messages);
    }

    public static NodeWizardValidationResult ValidateAll(NodeWizardDraft draft, IReadOnlyList<NodeSummaryDto> existingNodes)
        => NodeWizardValidationResult.Combine(
            ValidateType(draft, existingNodes),
            ValidateStorage(draft, existingNodes),
            ValidateNetwork(draft, existingNodes));

    private static bool IsBrokerCapableRole(NodeSummaryDto node)
        => IsBrokerCapableRole(node.Role);

    private static bool IsBrokerCapableRole(string? role)
        => string.Equals(role, "Broker", StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, "ControllerBroker", StringComparison.OrdinalIgnoreCase);

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizeProvider(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    private static bool IsValidHttpUrl(string candidate)
        => Uri.TryCreate(candidate, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && !string.IsNullOrWhiteSpace(uri.Host);
}