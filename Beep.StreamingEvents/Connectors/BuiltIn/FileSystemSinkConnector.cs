using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Connectors.BuiltIn;

/// <summary>
/// Sink connector that writes records to files.
/// <para>Properties:</para>
/// <list type="bullet">
///   <item><c>directory.path</c> — Output directory (required)</item>
///   <item><c>file.prefix</c> — Filename prefix (default: "output")</item>
///   <item><c>file.format</c> — "jsonl" or "csv" (default: jsonl)</item>
///   <item><c>max.records.per.file</c> — Records before rotating to a new file (default: 10000)</item>
///   <item><c>file.flush.count</c> — Flush to disk every N records (default: 100)</item>
/// </list>
/// </summary>
[Connector("FileSystemSink", "Sink", Description = "Write messages to files")]
public sealed class FileSystemSinkConnector : ISinkConnector
{
    private ConnectorConfig _config;
    private string _directoryPath;
    private string _filePrefix;
    private string _format;
    private int _maxRecordsPerFile;
    private int _flushCount;

    private StreamWriter _writer;
    private int _currentRecordCount;
    private int _fileIndex;
    private int _unflushedCount;
    private readonly object _writeLock = new();

    public string Name { get; private set; } = string.Empty;
    public string Type => "FileSystemSink";
    public ConnectorStatus Status { get; private set; }

    public Task InitializeAsync(ConnectorConfig config, CancellationToken ct = default)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
        Name = config.ConnectorName;
        _directoryPath = config.GetString("directory.path")
            ?? throw new ArgumentException("Property 'directory.path' is required");
        _filePrefix = config.GetString("file.prefix", "output");
        _format = config.GetString("file.format", "jsonl").ToLowerInvariant();
        _maxRecordsPerFile = config.GetInt("max.records.per.file", 10_000);
        _flushCount = config.GetInt("file.flush.count", 100);

        if (_format != "jsonl" && _format != "csv")
            throw new ArgumentException($"Unsupported file.format '{_format}'. Use 'jsonl' or 'csv'.");

        if (!Directory.Exists(_directoryPath))
            Directory.CreateDirectory(_directoryPath);

        Status = ConnectorStatus.Unassigned;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken ct = default)
    {
        RotateFile();
        Status = ConnectorStatus.Running;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken ct = default)
    {
        Status = ConnectorStatus.Stopped;
        CloseWriter();
        return Task.CompletedTask;
    }

    public Task PutAsync(IReadOnlyList<ConnectorRecord> records, CancellationToken ct = default)
    {
        if (records is null or { Count: 0 }) return Task.CompletedTask;

        lock (_writeLock)
        {
            foreach (var record in records)
            {
                if (_currentRecordCount >= _maxRecordsPerFile)
                    RotateFile();

                var line = _format == "csv"
                    ? FormatCsv(record)
                    : FormatJsonl(record);

                _writer.WriteLine(line);
                _currentRecordCount++;
                _unflushedCount++;

                if (_unflushedCount >= _flushCount)
                {
                    _writer.Flush();
                    _unflushedCount = 0;
                }
            }
        }

        return Task.CompletedTask;
    }

    public Task FlushAsync(CancellationToken ct = default)
    {
        lock (_writeLock)
        {
            _writer?.Flush();
            _unflushedCount = 0;
        }
        return Task.CompletedTask;
    }

    private static string FormatJsonl(ConnectorRecord record)
    {
        return JsonSerializer.Serialize(new
        {
            key = record.Key,
            value = record.Value != null ? Encoding.UTF8.GetString(record.Value) : null,
            timestamp = record.Timestamp,
            partition = record.SourcePartition,
            offset = record.SourceOffset,
        });
    }

    private static string FormatCsv(ConnectorRecord record)
    {
        var value = record.Value != null ? Encoding.UTF8.GetString(record.Value) : string.Empty;
        // Escape CSV fields
        var escapedKey = EscapeCsv(record.Key ?? string.Empty);
        var escapedValue = EscapeCsv(value);
        return $"{escapedKey},{escapedValue},{record.Timestamp:O},{record.SourcePartition},{record.SourceOffset}";
    }

    private static string EscapeCsv(string field)
    {
        if (field.Contains(',') || field.Contains('"') || field.Contains('\n'))
            return $"\"{field.Replace("\"", "\"\"")}\"";
        return field;
    }

    private void RotateFile()
    {
        CloseWriter();
        var ext = _format == "csv" ? "csv" : "jsonl";
        var timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");
        var fileName = $"{_filePrefix}-{timestamp}-{_fileIndex}.{ext}";
        var filePath = Path.Combine(_directoryPath, fileName);
        _writer = new StreamWriter(filePath, append: false, Encoding.UTF8) { AutoFlush = false };

        if (_format == "csv" && _currentRecordCount == 0 && _fileIndex == 0)
            _writer.WriteLine("key,value,timestamp,partition,offset");

        _currentRecordCount = 0;
        _fileIndex++;
    }

    private void CloseWriter()
    {
        if (_writer != null)
        {
            _writer.Flush();
            _writer.Dispose();
            _writer = null;
        }
    }

    public ValueTask DisposeAsync()
    {
        CloseWriter();
        return ValueTask.CompletedTask;
    }
}
