using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Messaging;

/// <summary>
/// Implementation of <see cref="IStreamingAdminMessageService"/>.  Holds
/// <see cref="IDlqReprocessor"/> and <see cref="IOutboxStore"/> so they are no longer
/// required in the root <see cref="StreamingAdminService"/> constructor.
/// </summary>
public sealed class StreamingAdminMessageService : IStreamingAdminMessageService
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private readonly IStreamStorageProvider         _storageProvider;
    private readonly IDlqReprocessor                _dlqReprocessor;
    private readonly IOutboxStore                   _outboxStore;
    private readonly ILogger<StreamingAdminService> _logger;

    public StreamingAdminMessageService(
        IStreamStorageProvider         storageProvider,
        IDlqReprocessor                dlqReprocessor,
        IOutboxStore                   outboxStore,
        ILogger<StreamingAdminService> logger)
    {
        ArgumentNullException.ThrowIfNull(storageProvider);
        ArgumentNullException.ThrowIfNull(dlqReprocessor);
        ArgumentNullException.ThrowIfNull(outboxStore);
        ArgumentNullException.ThrowIfNull(logger);

        _storageProvider = storageProvider;
        _dlqReprocessor  = dlqReprocessor;
        _outboxStore     = outboxStore;
        _logger          = logger;
    }

    // ── Messages ──────────────────────────────────────────────────────────

    public async Task<OperationResult<PagedResult<MessageDto>>> GetMessagesAsync(
        string topic, MessageFilterViewModel filter, CancellationToken ct = default)
    {
        try
        {
            var normalizedFilter = NormalizeFilter(filter);
            var messages = await ReadFilteredMessagesAsync(topic, normalizedFilter, ct).ConfigureAwait(false);

            return OperationResult<PagedResult<MessageDto>>.Ok(
                PagedResult<MessageDto>.From(messages, messages.Count, 1, normalizedFilter.PageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read messages from topic {Topic}", topic);
            return OperationResult<PagedResult<MessageDto>>.Fail(
                $"Failed to read messages: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> ProduceMessageAsync(
        ProduceMessageViewModel vm, CancellationToken ct = default)
    {
        try
        {
            var encoding = NormalizeValueEncoding(vm.ValueEncoding);
            var headers = vm.Headers is null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(vm.Headers, StringComparer.OrdinalIgnoreCase);

            byte[] payload;
            switch (encoding)
            {
                case "json":
                    if (!IsJson(vm.Value))
                        return OperationResult<bool>.Fail("JSON payload is invalid.", 400);

                    payload = Encoding.UTF8.GetBytes(vm.Value);
                    break;
                case "base64":
                    try
                    {
                        payload = Convert.FromBase64String(vm.Value);
                    }
                    catch (FormatException)
                    {
                        return OperationResult<bool>.Fail("Binary payloads must be base64 encoded.", 400);
                    }

                    break;
                default:
                    payload = Encoding.UTF8.GetBytes(vm.Value);
                    encoding = "utf8";
                    break;
            }

            ApplyDefaultHeaders(headers, encoding);

            var message = new StoredMessage
            {
                Key       = vm.Key ?? string.Empty,
                Value     = payload,
                Headers   = headers,
                EventType = "admin.test.message",
                EventId   = Guid.NewGuid().ToString(),
            };

            await _storageProvider.AppendAsync(vm.Topic, 0, message, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to produce message to topic {Topic}", vm.Topic);
            return OperationResult<bool>.Fail($"Failed to produce message: {ex.Message}", 500);
        }
    }

    private async Task<List<MessageDto>> ReadFilteredMessagesAsync(
        string topic,
        MessageFilterViewModel filter,
        CancellationToken ct)
    {
        var pageSize = filter.PageSize;
        var batchSize = Math.Clamp(Math.Max(pageSize * 2, 100), pageSize, 1000);
        var nextOffset = Math.Max(0L, filter.FromOffset);
        var results = new List<MessageDto>(pageSize);

        while (results.Count < pageSize)
        {
            ct.ThrowIfCancellationRequested();

            var batch = await _storageProvider
                .ReadAsync(topic, 0, nextOffset, batchSize, ct)
                .ConfigureAwait(false);

            if (batch.Count == 0)
                break;

            foreach (var message in batch)
            {
                if (!MatchesFilter(message, filter))
                    continue;

                results.Add(ToMessageDto(topic, 0, message));
                if (results.Count >= pageSize)
                    break;
            }

            if (batch.Count < batchSize)
                break;

            nextOffset = batch[^1].Offset + 1;
        }

        return results;
    }

    private static MessageFilterViewModel NormalizeFilter(MessageFilterViewModel filter)
        => new()
        {
            PageSize = Math.Clamp(filter.PageSize <= 0 ? 50 : filter.PageSize, 1, 10_000),
            FromOffset = Math.Max(0, filter.FromOffset),
            KeyFilter = NormalizeTerm(filter.KeyFilter),
            ValueFilter = NormalizeTerm(filter.ValueFilter),
            HeaderFilter = NormalizeTerm(filter.HeaderFilter),
            FromTimestamp = filter.FromTimestamp,
            ToTimestamp = filter.ToTimestamp,
        };

    private static string? NormalizeTerm(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool MatchesFilter(StoredMessage message, MessageFilterViewModel filter)
    {
        if (filter.FromTimestamp.HasValue && message.Timestamp < filter.FromTimestamp.Value.UtcDateTime)
            return false;

        if (filter.ToTimestamp.HasValue && message.Timestamp > filter.ToTimestamp.Value.UtcDateTime)
            return false;

        if (!string.IsNullOrWhiteSpace(filter.KeyFilter) &&
            (string.IsNullOrWhiteSpace(message.Key) || !message.Key.Contains(filter.KeyFilter, StringComparison.OrdinalIgnoreCase)))
            return false;

        if (!string.IsNullOrWhiteSpace(filter.ValueFilter))
        {
            var encoding = DetermineValueEncoding(message);
            var value = DecodeValue(message.Value, encoding);
            if (string.IsNullOrWhiteSpace(value) || !value.Contains(filter.ValueFilter, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        if (!string.IsNullOrWhiteSpace(filter.HeaderFilter))
        {
            var match = message.Headers is not null && message.Headers.Any(header =>
                header.Key.Contains(filter.HeaderFilter, StringComparison.OrdinalIgnoreCase)
                || header.Value.Contains(filter.HeaderFilter, StringComparison.OrdinalIgnoreCase)
                || $"{header.Key}:{header.Value}".Contains(filter.HeaderFilter, StringComparison.OrdinalIgnoreCase));

            if (!match)
                return false;
        }

        return true;
    }

    private static MessageDto ToMessageDto(string topic, int partition, StoredMessage message)
    {
        var encoding = DetermineValueEncoding(message);

        return new MessageDto
        {
            Topic = topic,
            Partition = partition,
            Offset = message.Offset,
            Key = string.IsNullOrWhiteSpace(message.Key) ? null : message.Key,
            Value = DecodeValue(message.Value, encoding),
            ValueEncoding = encoding,
            SizeBytes = message.Value?.LongLength ?? 0,
            Timestamp = new DateTimeOffset(DateTime.SpecifyKind(message.Timestamp, DateTimeKind.Utc)),
            Headers = message.Headers?.ToDictionary(kvp => kvp.Key, kvp => kvp.Value)
                ?? new Dictionary<string, string>(),
        };
    }

    private static string DetermineValueEncoding(StoredMessage message)
    {
        if (message.Headers is not null)
        {
            if (message.Headers.TryGetValue("content-transfer-encoding", out var transferEncoding)
                && transferEncoding.Equals("base64", StringComparison.OrdinalIgnoreCase))
                return "base64";

            if (message.Headers.TryGetValue("content-type", out var contentType))
            {
                if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
                    return "json";

                if (contentType.Contains("octet-stream", StringComparison.OrdinalIgnoreCase))
                    return "base64";
            }
        }

        if (message.Value is null || message.Value.Length == 0)
            return "utf8";

        if (!TryDecodeUtf8(message.Value, out var text))
            return "base64";

        return IsJson(text) ? "json" : "utf8";
    }

    private static string DecodeValue(byte[]? payload, string encoding)
    {
        if (payload is null || payload.Length == 0)
            return string.Empty;

        if (encoding == "base64")
            return Convert.ToBase64String(payload);

        return TryDecodeUtf8(payload, out var text)
            ? text
            : Convert.ToBase64String(payload);
    }

    private static bool TryDecodeUtf8(byte[] payload, out string text)
    {
        try
        {
            text = StrictUtf8.GetString(payload);
            return true;
        }
        catch (DecoderFallbackException)
        {
            text = string.Empty;
            return false;
        }
    }

    private static bool IsJson(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.TrimStart();
        if (!trimmed.StartsWith('{') && !trimmed.StartsWith('['))
            return false;

        try
        {
            using var _ = JsonDocument.Parse(value);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string NormalizeValueEncoding(string? encoding)
        => encoding?.Trim().ToLowerInvariant() switch
        {
            "json" => "json",
            "binary" => "base64",
            "base64" => "base64",
            _ => "utf8",
        };

    private static void ApplyDefaultHeaders(IDictionary<string, string> headers, string encoding)
    {
        if (encoding == "json")
        {
            headers.TryAdd("content-type", "application/json");
            return;
        }

        if (encoding == "base64")
        {
            headers.TryAdd("content-type", "application/octet-stream");
            headers.TryAdd("content-transfer-encoding", "base64");
            return;
        }

        headers.TryAdd("content-type", "text/plain; charset=utf-8");
    }

    // ── DLQ ───────────────────────────────────────────────────────────────

    public async Task<OperationResult<PagedResult<DlqEntryDto>>> GetDlqEntriesAsync(
        string dlqTopic, PaginationRequest pagination, CancellationToken ct = default)
    {
        try
        {
            var buffer = new List<DlqEntryDto>();

            await foreach (var env in _dlqReprocessor
                .PeekAsync(dlqTopic, 1000, ct)
                .ConfigureAwait(false))
            {
                buffer.Add(new DlqEntryDto
                {
                    EntryId      = env.OriginalEventId,
                    Topic        = env.OriginalTopic,
                    Payload      = env.OriginalPayload?.ToString() ?? string.Empty,
                    ErrorMessage = env.FailureReason,
                    EnqueuedAt   = env.LastFailureAt,
                    RetryCount   = env.RetryCount,
                });
            }

            var paged = buffer.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            return OperationResult<PagedResult<DlqEntryDto>>.Ok(
                PagedResult<DlqEntryDto>.From(paged, buffer.Count, pagination.Page, pagination.PageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list DLQ entries from topic {Topic}", dlqTopic);
            return OperationResult<PagedResult<DlqEntryDto>>.Fail(
                $"Failed to retrieve DLQ entries: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> ReplayDlqEntryAsync(
        string dlqTopic, string entryId, CancellationToken ct = default)
    {
        try
        {
            var request = new DlqReprocessRequest
            {
                DlqTopicName    = dlqTopic,
                Filter          = env => env.OriginalEventId == entryId,
                MaxMessages     = 1,
                ResetRetryCount = true,
            };

            var result = await _dlqReprocessor.ReprocessAsync(request, ct).ConfigureAwait(false);
            return OperationResult<bool>.Ok(result.Reprocessed > 0);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to replay DLQ entry {EntryId} from {Topic}", entryId, dlqTopic);
            return OperationResult<bool>.Fail($"Failed to replay entry: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<int>> PurgeDlqAsync(
        string dlqTopic, CancellationToken ct = default)
    {
        try
        {
            var count = await _dlqReprocessor.PurgeAsync(dlqTopic, null, ct).ConfigureAwait(false);
            return OperationResult<int>.Ok(count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to purge DLQ topic {Topic}", dlqTopic);
            return OperationResult<int>.Fail($"Failed to purge DLQ: {ex.Message}", 500);
        }
    }

    // ── Outbox ────────────────────────────────────────────────────────────

    public async Task<OperationResult<PagedResult<OutboxEntryDto>>> GetOutboxEntriesAsync(
        PaginationRequest pagination, CancellationToken ct = default)
    {
        try
        {
            var records = await _outboxStore
                .FetchPendingAsync(int.MaxValue, ct)
                .ConfigureAwait(false);

            var dtos = records.Select(r => new OutboxEntryDto
            {
                EntryId    = r.OutboxId,
                Topic      = r.Topic ?? string.Empty,
                QueuedAt   = new DateTimeOffset(r.CreatedAt, TimeSpan.Zero),
                RetryCount = r.AttemptCount,
                Status     = r.Status,
            }).ToList();

            var paged = dtos.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            return OperationResult<PagedResult<OutboxEntryDto>>.Ok(
                PagedResult<OutboxEntryDto>.From(paged, dtos.Count, pagination.Page, pagination.PageSize));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to retrieve outbox entries");
            return OperationResult<PagedResult<OutboxEntryDto>>.Fail(
                $"Failed to retrieve outbox entries: {ex.Message}", 500);
        }
    }
}
