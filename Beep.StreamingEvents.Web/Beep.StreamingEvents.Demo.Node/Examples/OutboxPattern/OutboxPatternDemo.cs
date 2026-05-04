using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Demo.Shared;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Examples.OutboxPattern;

internal sealed class OutboxPatternDemo : DemoNodeBase
{
    private const string OrdersTopic = "orders-outbox-demo";

    private string? _isolatedConfigFile;

    protected override string DefaultConfigFile => _isolatedConfigFile ??= CreateIsolatedConfigFile();
    protected override string BannerTitle => "   Beep Streaming - Outbox Pattern Demo     ";
    protected override bool ShowIdleNotice => false;

    protected override async Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken)
    {
        var nodeId = context.Options.NodeId;
        var sqliteConnectionString = ResolveSqliteConnectionString(context.Options.Configuration);
        var outboxStore = new SQLiteOutboxStore(sqliteConnectionString);

        await InitializeDatabaseAsync(sqliteConnectionString, cancellationToken).ConfigureAwait(false);

        var topicDescriptors = DemoTopicCreator.CreateTopics([OrdersTopic], fallbackOwnerService: "outbox-pattern-demo");
        await DemoTopicCreator.EnsureTopicsAsync(context.Coordinator, topicDescriptors, cancellationToken).ConfigureAwait(false);
        await DemoTopicCreator.WaitForTopicsAsync(
            context.Coordinator,
            context.Runtime.StorageProvider,
            topicDescriptors,
            TimeSpan.FromMilliseconds(250),
            cancellationToken).ConfigureAwait(false);

        Console.WriteLine(
            $"[{nodeId}] Outbox demo: commit an order row and an outbox row in one SQLite transaction, then let the dispatcher publish that durable outbox entry later.");

        var receivedOrder = new TaskCompletionSource<OutboxOrderPlacedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var consumerCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var consumerTask = RunConsumerAsync(context.Coordinator, nodeId, receivedOrder, consumerCts.Token);

        try
        {
            var command = new SubmitOutboxOrderCommand(
                OrderId: "ORD-OUTBOX-1",
                CustomerId: "CUST-OUTBOX-1",
                TotalAmount: 87.45m,
                CreatedAtUtc: DateTime.UtcNow);

            var committed = await CommitBusinessTransactionAsync(sqliteConnectionString, command, cancellationToken).ConfigureAwait(false);
            var storedOrder = await LoadOrderAsync(sqliteConnectionString, command.OrderId, cancellationToken).ConfigureAwait(false);
            if (storedOrder is null)
            {
                Console.Error.WriteLine($"[{nodeId}] The business row was not persisted to SQLite.");
                return 1;
            }

            Console.WriteLine(
                $"[{nodeId}] business transaction committed -> order={storedOrder.OrderId}, status={storedOrder.Status}, outbox={committed.OutboxId}, db={sqliteConnectionString}");

            var pendingBeforeDispatch = await outboxStore.FetchPendingAsync(10, cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"[{nodeId}] pending outbox entries before dispatcher start -> {pendingBeforeDispatch.Count}");

            if (!pendingBeforeDispatch.Any(record => string.Equals(record.OutboxId, committed.OutboxId, StringComparison.Ordinal)))
            {
                Console.Error.WriteLine($"[{nodeId}] Expected committed outbox record {committed.OutboxId} to be pending before dispatcher startup.");
                return 1;
            }

            if (await CompletesWithinAsync(receivedOrder.Task, TimeSpan.FromMilliseconds(1200), cancellationToken).ConfigureAwait(false))
            {
                Console.Error.WriteLine($"[{nodeId}] The consumer observed an order event before the outbox dispatcher started.");
                return 1;
            }

            Console.WriteLine($"[{nodeId}] broker publish has not happened yet; the business write is durable while the outbox row stays pending.");

            context.Coordinator.EnableOutbox(outboxStore, pollInterval: TimeSpan.FromMilliseconds(200), batchSize: 10);
            Console.WriteLine($"[{nodeId}] outbox dispatcher enabled -> polling SQLite outbox every 200 ms.");

            var observed = await WaitForReceiptAsync(receivedOrder.Task, cancellationToken).ConfigureAwait(false);
            if (observed is null)
            {
                Console.Error.WriteLine($"[{nodeId}] Timed out waiting for the dispatcher to publish the committed outbox record.");
                return 1;
            }

            var outboxSnapshot = await WaitForOutboxDispatchAsync(sqliteConnectionString, committed.OutboxId, cancellationToken).ConfigureAwait(false);
            if (outboxSnapshot is null || !string.Equals(outboxSnapshot.Status, "Dispatched", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"[{nodeId}] Timed out waiting for outbox row {committed.OutboxId} to transition to Dispatched.");
                return 1;
            }

            var pendingAfterDispatch = await outboxStore.FetchPendingAsync(10, cancellationToken).ConfigureAwait(false);
            Console.WriteLine(
                $"[{nodeId}] consumer observed {observed.OrderId}; outbox status={outboxSnapshot.Status}; pending after dispatch={pendingAfterDispatch.Count}");

            Console.WriteLine(
                $"[{nodeId}] Outbox pattern demo complete. The order row committed before broker publish, and the dispatcher later drained the SQLite outbox into the stream.");
            return 0;
        }
        finally
        {
            consumerCts.Cancel();
            await AwaitConsumerShutdownAsync(consumerTask).ConfigureAwait(false);
        }
    }

    private static async Task RunConsumerAsync(
        EventStreamingCoordinator coordinator,
        string nodeId,
        TaskCompletionSource<OutboxOrderPlacedEvent> receivedOrder,
        CancellationToken cancellationToken)
    {
        var subscription = new SubscriptionDescriptor
        {
            TopicName = OrdersTopic,
            GroupPolicy = new ConsumerGroupPolicy { GroupId = $"outbox-demo-{nodeId}" }
        };

        try
        {
            await coordinator.ConsumeAsync<OutboxOrderPlacedEvent>(subscription, async (received, _) =>
            {
                var payload = received.Envelope.Payload;
                Console.WriteLine(
                    $"[{nodeId}] consumer -> observed order event {payload.OrderId} for {payload.CustomerId} totaling {payload.TotalAmount:F2}");
                receivedOrder.TrySetResult(payload);

                return EventProcessingResult.Success(
                    received.Envelope.EventId,
                    received.Envelope.Topic,
                    TimeSpan.Zero);
            }, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task<CommittedOrderResult> CommitBusinessTransactionAsync(
        string sqliteConnectionString,
        SubmitOutboxOrderCommand command,
        CancellationToken cancellationToken)
    {
        var eventPayload = new OutboxOrderPlacedEvent(command.OrderId, command.CustomerId, command.TotalAmount, command.CreatedAtUtc);
        var serializer = new JsonEventSerializer();
        var outboxId = $"outbox-{command.OrderId.ToLowerInvariant()}-{Guid.NewGuid():N}";
        var correlationId = $"corr-{command.OrderId.ToLowerInvariant()}-{Guid.NewGuid():N}";
        var eventId = $"evt-{command.OrderId.ToLowerInvariant()}-{Guid.NewGuid():N}";
        var createdAt = DateTime.UtcNow;

        await using var connection = new SqliteConnection(sqliteConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        var sqliteTransaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = sqliteTransaction;

        await using (var insertOrder = connection.CreateCommand())
        {
            insertOrder.Transaction = transaction;
            insertOrder.CommandText = @"
                INSERT INTO orders
                    (order_id, customer_id, total_amount, status, created_at)
                VALUES
                    (@orderId, @customerId, @totalAmount, @status, @createdAt);";
            insertOrder.Parameters.AddWithValue("@orderId", command.OrderId);
            insertOrder.Parameters.AddWithValue("@customerId", command.CustomerId);
            insertOrder.Parameters.AddWithValue("@totalAmount", command.TotalAmount);
            insertOrder.Parameters.AddWithValue("@status", "Accepted");
            insertOrder.Parameters.AddWithValue("@createdAt", createdAt.ToString("o"));
            await insertOrder.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await using (var insertOutbox = connection.CreateCommand())
        {
            insertOutbox.Transaction = transaction;
            insertOutbox.CommandText = @"
                INSERT INTO outbox_messages
                    (outbox_id, idempotency_key, topic, event_type, event_id,
                     payload, content_type, partition_key, correlation_id,
                     created_at, dispatched_at, failed_at, attempt_count, status, failure_reason)
                VALUES
                    (@outboxId, @idempotencyKey, @topic, @eventType, @eventId,
                     @payload, @contentType, @partitionKey, @correlationId,
                     @createdAt, NULL, NULL, 0, 'Pending', NULL);";
            insertOutbox.Parameters.AddWithValue("@outboxId", outboxId);
            insertOutbox.Parameters.AddWithValue("@idempotencyKey", $"order-{command.OrderId}");
            insertOutbox.Parameters.AddWithValue("@topic", OrdersTopic);
            insertOutbox.Parameters.AddWithValue("@eventType", typeof(OutboxOrderPlacedEvent).FullName ?? typeof(OutboxOrderPlacedEvent).Name);
            insertOutbox.Parameters.AddWithValue("@eventId", eventId);
            insertOutbox.Parameters.AddWithValue("@payload", serializer.Serialize(eventPayload).ToArray());
            insertOutbox.Parameters.AddWithValue("@contentType", serializer.ContentType);
            insertOutbox.Parameters.AddWithValue("@partitionKey", command.CustomerId);
            insertOutbox.Parameters.AddWithValue("@correlationId", correlationId);
            insertOutbox.Parameters.AddWithValue("@createdAt", createdAt.ToString("o"));
            await insertOutbox.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new CommittedOrderResult(command.OrderId, outboxId);
    }

    private static async Task InitializeDatabaseAsync(string sqliteConnectionString, CancellationToken cancellationToken)
    {
        var connectionBuilder = new SqliteConnectionStringBuilder(sqliteConnectionString);
        if (!string.IsNullOrWhiteSpace(connectionBuilder.DataSource))
        {
            var databasePath = Path.GetFullPath(connectionBuilder.DataSource);
            var databaseDirectory = Path.GetDirectoryName(databasePath);
            if (!string.IsNullOrWhiteSpace(databaseDirectory))
                Directory.CreateDirectory(databaseDirectory);
        }

        await using var connection = new SqliteConnection(sqliteConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = @"
            CREATE TABLE IF NOT EXISTS orders (
                order_id TEXT PRIMARY KEY,
                customer_id TEXT NOT NULL,
                total_amount REAL NOT NULL,
                status TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS outbox_messages (
                outbox_id TEXT PRIMARY KEY,
                idempotency_key TEXT,
                topic TEXT,
                event_type TEXT,
                event_id TEXT,
                payload BLOB,
                content_type TEXT NOT NULL DEFAULT 'application/json',
                partition_key TEXT,
                correlation_id TEXT,
                created_at TEXT NOT NULL,
                dispatched_at TEXT,
                failed_at TEXT,
                attempt_count INTEGER NOT NULL DEFAULT 0,
                status TEXT NOT NULL DEFAULT 'Pending',
                failure_reason TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_outbox_status_created ON outbox_messages (status, created_at);";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<OrderSnapshot?> LoadOrderAsync(
        string sqliteConnectionString,
        string orderId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(sqliteConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT order_id, customer_id, total_amount, status, created_at
            FROM orders
            WHERE order_id = @orderId;";
        command.Parameters.AddWithValue("@orderId", orderId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        return new OrderSnapshot(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetDecimal(2),
            reader.GetString(3),
            DateTime.Parse(reader.GetString(4)));
    }

    private static async Task<OutboxSnapshot?> LoadOutboxSnapshotAsync(
        string sqliteConnectionString,
        string outboxId,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(sqliteConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = @"
            SELECT outbox_id, status, dispatched_at, failure_reason, attempt_count
            FROM outbox_messages
            WHERE outbox_id = @outboxId;";
        command.Parameters.AddWithValue("@outboxId", outboxId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        return new OutboxSnapshot(
            reader.GetString(0),
            reader.GetString(1),
            reader.IsDBNull(2) ? null : DateTime.Parse(reader.GetString(2)),
            reader.IsDBNull(3) ? null : reader.GetString(3),
            reader.GetInt32(4));
    }

    private static async Task<OutboxOrderPlacedEvent?> WaitForReceiptAsync(
        Task<OutboxOrderPlacedEvent> receivedOrderTask,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            return await receivedOrderTask.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task<OutboxSnapshot?> WaitForOutboxDispatchAsync(
        string sqliteConnectionString,
        string outboxId,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));

        try
        {
            while (true)
            {
                timeoutCts.Token.ThrowIfCancellationRequested();

                var snapshot = await LoadOutboxSnapshotAsync(sqliteConnectionString, outboxId, cancellationToken).ConfigureAwait(false);
                if (snapshot is not null && string.Equals(snapshot.Status, "Dispatched", StringComparison.OrdinalIgnoreCase))
                    return snapshot;

                await Task.Delay(TimeSpan.FromMilliseconds(200), timeoutCts.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task<bool> CompletesWithinAsync(Task task, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var delayTask = Task.Delay(timeout, cancellationToken);
        var completed = await Task.WhenAny(task, delayTask).ConfigureAwait(false);
        return completed == task;
    }

    private static async Task AwaitConsumerShutdownAsync(Task consumerTask)
    {
        try
        {
            await consumerTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static string ResolveSqliteConnectionString(IConfiguration configuration)
        => configuration["outbox:sqlite:connectionString"]
            ?? throw new InvalidOperationException("The outbox demo requires outbox:sqlite:connectionString in the config.");

    private static string CreateIsolatedConfigFile()
    {
        var templatePath = ResolveTemplateConfigPath();
        var root = JsonNode.Parse(File.ReadAllText(templatePath))?.AsObject()
            ?? throw new InvalidOperationException($"Unable to load demo config template '{templatePath}'.");

        var runId = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}";
        var storageDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "outbox-pattern", runId);
        var sqlitePath = Path.Combine(storageDir, "orders-outbox.db");
        var tempConfigDir = Path.Combine(Path.GetTempPath(), "beep-streamingevents-demo", "configs");
        Directory.CreateDirectory(tempConfigDir);

        var storage = root["storage"] as JsonObject ?? new JsonObject();
        root["storage"] = storage;

        var file = storage["file"] as JsonObject ?? new JsonObject();
        storage["file"] = file;
        file["dataDir"] = storageDir;

        var outbox = root["outbox"] as JsonObject ?? new JsonObject();
        root["outbox"] = outbox;

        var sqlite = outbox["sqlite"] as JsonObject ?? new JsonObject();
        outbox["sqlite"] = sqlite;
        sqlite["connectionString"] = $"Data Source={sqlitePath}";

        var configPath = Path.Combine(tempConfigDir, $"outbox-pattern-{runId}.json");
        File.WriteAllText(configPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return configPath;
    }

    private static string ResolveTemplateConfigPath()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "config", "outbox-pattern.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "Beep.StreamingEvents.Web", "Beep.StreamingEvents.Demo.Node", "config", "outbox-pattern.json"),
            Path.Combine(AppContext.BaseDirectory, "config", "outbox-pattern.json")
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return candidate;
        }

        throw new FileNotFoundException(
            "Unable to locate the outbox-pattern demo config template.",
            string.Join(Environment.NewLine, candidates));
    }

    private sealed record SubmitOutboxOrderCommand(string OrderId, string CustomerId, decimal TotalAmount, DateTime CreatedAtUtc);

    private sealed record OutboxOrderPlacedEvent(string OrderId, string CustomerId, decimal TotalAmount, DateTime CreatedAtUtc);

    private sealed record OrderSnapshot(string OrderId, string CustomerId, decimal TotalAmount, string Status, DateTime CreatedAtUtc);

    private sealed record OutboxSnapshot(string OutboxId, string Status, DateTime? DispatchedAtUtc, string? FailureReason, int AttemptCount);

    private sealed record CommittedOrderResult(string OrderId, string OutboxId);
}