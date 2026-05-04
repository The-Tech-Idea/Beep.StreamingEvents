using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Connectors;
using TheTechIdea.Beep.StreamandEvents.Connectors.BuiltIn;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.Connectors;

internal sealed class ConnectorsDemo : DemoNodeBase
{
    private const string TopicName = "connector-files-demo";

    private string? _isolatedConfigFile;

    protected override string DefaultConfigFile => _isolatedConfigFile ??= CreateIsolatedConfigFile();
    protected override string BannerTitle => "   Beep Streaming - Connectors Demo         ";
    protected override bool ShowIdleNotice => false;

    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var paths = ResolveConnectorPaths(context.Options.Configuration, context.Options.StorageDataDir);

        Directory.CreateDirectory(paths.InboxDir);
        Directory.CreateDirectory(paths.ProcessedDir);
        Directory.CreateDirectory(paths.ExportDir);

        var topicDescriptors = DemoTopicCreator.CreateTopics([TopicName], fallbackOwnerService: "connectors-demo");
        await DemoTopicCreator.EnsureTopicsAsync(context.Coordinator, topicDescriptors, cancellationToken).ConfigureAwait(false);
        await DemoTopicCreator.WaitForTopicsAsync(
            context.Coordinator,
            context.Runtime.StorageProvider,
            topicDescriptors,
            TimeSpan.FromMilliseconds(250),
            cancellationToken).ConfigureAwait(false);

        Console.WriteLine($"[{nodeId}] Connectors demo: drop files into an inbox, ingest them through a source connector, then fan them back out through a sink connector.");

        await using var manager = new ConnectorManager(context.Runtime.StorageProvider);
        manager.RegisterSourceConnector<FileSystemSourceConnector>("FileSystemSource");
        manager.RegisterSinkConnector<FileSystemSinkConnector>("FileSystemSink");

        await manager.DeployAsync(new ConnectorConfig
        {
            ConnectorName = "connector-file-sink",
            ConnectorClass = "FileSystemSink",
            Topic = TopicName,
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["directory.path"] = paths.ExportDir,
                ["file.prefix"] = "connector-export",
                ["file.format"] = "jsonl",
                ["file.flush.count"] = "1",
                ["poll.interval.ms"] = "200",
                ["batch.size"] = "10"
            }
        }, cancellationToken).ConfigureAwait(false);

        await manager.DeployAsync(new ConnectorConfig
        {
            ConnectorName = "connector-file-source",
            ConnectorClass = "FileSystemSource",
            Topic = TopicName,
            Properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["directory.path"] = paths.InboxDir,
                ["file.pattern"] = "*.json",
                ["poll.interval.ms"] = "200",
                ["completed.action"] = "move",
                ["completed.directory"] = paths.ProcessedDir,
                ["read.mode"] = "whole",
                ["batch.size"] = "1",
                ["flush.interval.ms"] = "25"
            }
        }, cancellationToken).ConfigureAwait(false);

        var inputFiles = new[]
        {
            new ConnectorInputFile("order-001.json", "{" + "\"orderId\":\"ORD-CONNECTOR-1\",\"customerId\":\"CUST-CONNECTOR-1\",\"totalAmount\":19.95}"),
            new ConnectorInputFile("order-002.json", "{" + "\"orderId\":\"ORD-CONNECTOR-2\",\"customerId\":\"CUST-CONNECTOR-2\",\"totalAmount\":42.50}")
        };

        foreach (var inputFile in inputFiles)
        {
            var filePath = Path.Combine(paths.InboxDir, inputFile.FileName);
            await File.WriteAllTextAsync(filePath, inputFile.Content, cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"[{nodeId}] dropped source file -> {inputFile.FileName}");
        }

        var processed = await WaitForPipelineAsync(manager, context.Runtime.StorageProvider, paths, inputFiles, cancellationToken).ConfigureAwait(false);
        if (!processed)
        {
            Console.Error.WriteLine($"[{nodeId}] Timed out waiting for the source and sink connectors to process the demo files.");
            return 1;
        }

        var sourceState = manager.GetConnectorState("connector-file-source");
        var sinkState = manager.GetConnectorState("connector-file-sink");
        var health = await manager.GetHealthAsync(cancellationToken).ConfigureAwait(false);
        var storedMessages = await context.Runtime.StorageProvider.ReadAsync(TopicName, 0, 0, 10, cancellationToken).ConfigureAwait(false);

        await manager.PauseAsync("connector-file-source", cancellationToken).ConfigureAwait(false);
        await manager.PauseAsync("connector-file-sink", cancellationToken).ConfigureAwait(false);

        var outputLines = ReadAllExportLines(paths.ExportDir);

        Console.WriteLine(
            $"[{nodeId}] source processed={sourceState.RecordsProcessed}, sink processed={sinkState.RecordsProcessed}, degraded connectors={health.DegradedConnectors}");
        Console.WriteLine($"[{nodeId}] processed inbox files -> {Directory.GetFiles(paths.ProcessedDir, "*.json").Length}; exported lines -> {outputLines.Count}");

        if (health.DegradedConnectors != 0 || storedMessages.Count != inputFiles.Length || outputLines.Count < inputFiles.Length)
        {
            Console.Error.WriteLine($"[{nodeId}] Connector pipeline completed with unexpected health or record counts.");
            return 1;
        }

        foreach (var line in outputLines)
            Console.WriteLine($"[{nodeId}] sink export -> {line}");

        Console.WriteLine($"[{nodeId}] Connectors demo complete. Files flowed from inbox -> topic -> JSONL export using the built-in file system source and sink connectors.");
        return 0;
    }

    private static async Task<bool> WaitForPipelineAsync(
        ConnectorManager manager,
        IStreamStorageProvider storageProvider,
        ConnectorPaths paths,
        IReadOnlyList<ConnectorInputFile> inputFiles,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(20));

        try
        {
            while (true)
            {
                timeoutCts.Token.ThrowIfCancellationRequested();

                var sourceState = manager.GetConnectorState("connector-file-source");
                var sinkState = manager.GetConnectorState("connector-file-sink");
                var processedFiles = Directory.GetFiles(paths.ProcessedDir, "*.json").Length;
                var storedMessages = await storageProvider.ReadAsync(TopicName, 0, 0, 10, cancellationToken).ConfigureAwait(false);
                var exportedFiles = Directory.GetFiles(paths.ExportDir, "*.jsonl").Length;

                if (sourceState.RecordsProcessed >= inputFiles.Count
                    && sinkState.RecordsProcessed >= inputFiles.Count
                    && processedFiles >= inputFiles.Count
                    && storedMessages.Count >= inputFiles.Count
                    && exportedFiles > 0)
                    return true;

                await Task.Delay(TimeSpan.FromMilliseconds(250), timeoutCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private static List<string> ReadAllExportLines(string exportDir)
    {
        var lines = new List<string>();
        foreach (var file in Directory.GetFiles(exportDir, "*.jsonl").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);

            while (!reader.EndOfStream)
            {
                var line = reader.ReadLine();
                if (!string.IsNullOrWhiteSpace(line))
                    lines.Add(line);
            }
        }

        return lines;
    }

    private static ConnectorPaths ResolveConnectorPaths(IConfiguration configuration, string storageDataDir)
    {
        var storageRoot = string.Equals(storageDataDir, "(default)", StringComparison.Ordinal)
            ? Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "connectors-default")
            : storageDataDir;

        var inboxDir = configuration["demo:connectors:inboxDir"] ?? Path.Combine(storageRoot, "connectors", "inbox");
        var processedDir = configuration["demo:connectors:processedDir"] ?? Path.Combine(storageRoot, "connectors", "processed");
        var exportDir = configuration["demo:connectors:exportDir"] ?? Path.Combine(storageRoot, "connectors", "export");

        return new ConnectorPaths(inboxDir, processedDir, exportDir);
    }

    private static string CreateIsolatedConfigFile()
    {
        var templatePath = ResolveTemplateConfigPath();
        var root = JsonNode.Parse(File.ReadAllText(templatePath))?.AsObject()
            ?? throw new InvalidOperationException($"Unable to load demo config template '{templatePath}'.");

        var runId = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        var storageDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "connectors", runId);
        var connectorRoot = Path.Combine(storageDir, "connector-files");
        var inboxDir = Path.Combine(connectorRoot, "inbox");
        var processedDir = Path.Combine(connectorRoot, "processed");
        var exportDir = Path.Combine(connectorRoot, "export");
        var tempConfigDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "configs");
        Directory.CreateDirectory(tempConfigDir);

        var storage = root["storage"] as JsonObject ?? new JsonObject();
        root["storage"] = storage;

        var file = storage["file"] as JsonObject ?? new JsonObject();
        storage["file"] = file;
        file["dataDir"] = storageDir;

        var demo = root["demo"] as JsonObject ?? new JsonObject();
        root["demo"] = demo;

        var connectors = demo["connectors"] as JsonObject ?? new JsonObject();
        demo["connectors"] = connectors;
        connectors["inboxDir"] = inboxDir;
        connectors["processedDir"] = processedDir;
        connectors["exportDir"] = exportDir;

        var configPath = Path.Combine(tempConfigDir, $"connectors-{runId}.json");
        File.WriteAllText(configPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return configPath;
    }

    private static string ResolveTemplateConfigPath()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "config", "connectors.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Beep.StreamingEvents.Web", "Beep.StreamingEvents.Demo.Node", "config", "connectors.json"),
            Path.Combine(AppContext.BaseDirectory, "config", "connectors.json")
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(
            "Unable to locate the connectors demo config template.",
            string.Join(Environment.NewLine, candidates));
    }

    private sealed record ConnectorInputFile(string FileName, string Content);

    private sealed record ConnectorPaths(string InboxDir, string ProcessedDir, string ExportDir);
}