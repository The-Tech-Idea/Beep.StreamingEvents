using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Connectors.BuiltIn;

/// <summary>
/// Source connector that watches a directory for files and publishes their content as records.
/// <para>Properties:</para>
/// <list type="bullet">
///   <item><c>directory.path</c> — Directory to watch (required)</item>
///   <item><c>file.pattern</c> — Glob pattern for file names (default: *)</item>
///   <item><c>poll.interval.ms</c> — How often to scan (default: 5000)</item>
///   <item><c>completed.action</c> — What to do after reading: "none", "delete", "move" (default: none)</item>
///   <item><c>completed.directory</c> — Move destination when completed.action=move</item>
///   <item><c>read.mode</c> — "whole" reads entire file as one record; "lines" splits by newlines (default: whole)</item>
/// </list>
/// </summary>
[Connector("FileSystemSource", "Source", Description = "Watch a directory for new files")]
public sealed class FileSystemSourceConnector : ISourceConnector
{
    private ConnectorConfig _config;
    private string _directoryPath;
    private string _filePattern;
    private TimeSpan _pollInterval;
    private string _completedAction;
    private string _completedDirectory;
    private bool _lineMode;
    private readonly HashSet<string> _processedFiles = new(StringComparer.OrdinalIgnoreCase);
    private long _recordCount;

    public string Name { get; private set; } = string.Empty;
    public string Type => "FileSystemSource";
    public ConnectorStatus Status { get; private set; }

    public Task InitializeAsync(ConnectorConfig config, CancellationToken ct = default)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        Name = config.ConnectorName;
        _directoryPath = config.GetString("directory.path")
            ?? throw new ArgumentException("Property 'directory.path' is required");
        _filePattern = config.GetString("file.pattern", "*");
        _pollInterval = config.GetTimeSpan("poll.interval.ms", TimeSpan.FromSeconds(5));
        _completedAction = config.GetString("completed.action", "none").ToLowerInvariant();
        _completedDirectory = config.GetString("completed.directory", string.Empty);
        _lineMode = config.GetString("read.mode", "whole")
            .Equals("lines", StringComparison.OrdinalIgnoreCase);

        if (_completedAction == "move" && string.IsNullOrWhiteSpace(_completedDirectory))
            throw new ArgumentException("Property 'completed.directory' is required when completed.action=move");

        if (!Directory.Exists(_directoryPath))
            Directory.CreateDirectory(_directoryPath);

        if (_completedAction == "move" && !Directory.Exists(_completedDirectory))
            Directory.CreateDirectory(_completedDirectory);

        Status = ConnectorStatus.Unassigned;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        Status = ConnectorStatus.Running;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        Status = ConnectorStatus.Stopped;
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<ConnectorRecord> PollAsync(
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (!Directory.Exists(_directoryPath)) yield break;

        var files = Directory.GetFiles(_directoryPath, _filePattern);
        foreach (var filePath in files)
        {
            ct.ThrowIfCancellationRequested();
            if (_processedFiles.Contains(filePath)) continue;

            if (_lineMode)
            {
                var lines = await File.ReadAllLinesAsync(filePath, ct).ConfigureAwait(false);
                for (int i = 0; i < lines.Length; i++)
                {
                    var id = Interlocked.Increment(ref _recordCount);
                    yield return new ConnectorRecord
                    {
                        Key = Path.GetFileName(filePath),
                        Value = Encoding.UTF8.GetBytes(lines[i]),
                        Timestamp = DateTimeOffset.UtcNow,
                        SourcePartition = "0",
                        SourceOffset = id.ToString(),
                        Headers = new Dictionary<string, string>
                        {
                            ["source.file"] = filePath,
                            ["source.line"] = i.ToString(),
                        },
                    };
                }
            }
            else
            {
                var bytes = await File.ReadAllBytesAsync(filePath, ct).ConfigureAwait(false);
                var id = Interlocked.Increment(ref _recordCount);
                yield return new ConnectorRecord
                {
                    Key = Path.GetFileName(filePath),
                    Value = bytes,
                    Timestamp = DateTimeOffset.UtcNow,
                    SourcePartition = "0",
                    SourceOffset = id.ToString(),
                    Headers = new Dictionary<string, string>
                    {
                        ["source.file"] = filePath,
                    },
                };
            }

            _processedFiles.Add(filePath);
            HandleCompleted(filePath);
        }

        await Task.Delay(_pollInterval, ct).ConfigureAwait(false);
    }

    private void HandleCompleted(string filePath)
    {
        switch (_completedAction)
        {
            case "delete":
                File.Delete(filePath);
                break;
            case "move":
                var dest = Path.Combine(_completedDirectory, Path.GetFileName(filePath));
                File.Move(filePath, dest, overwrite: true);
                break;
            // "none" — leave the file in place
        }
    }

    public ValueTask DisposeAsync()
    {
        _processedFiles.Clear();
        return ValueTask.CompletedTask;
    }
}
