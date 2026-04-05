using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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

    public async Task<OperationResult<IReadOnlyList<MessageDto>>> GetMessagesAsync(
        string topic, MessageFilterViewModel filter, CancellationToken ct = default)
    {
        try
        {
            var messages = await _storageProvider
                .ReadAsync(topic, 0, filter.FromOffset, filter.PageSize, ct)
                .ConfigureAwait(false);

            IEnumerable<StoredMessage> query = messages;

            if (!string.IsNullOrEmpty(filter.KeyFilter))
                query = query.Where(m => m.Key != null &&
                    m.Key.Contains(filter.KeyFilter, StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrEmpty(filter.ValueFilter))
            {
                query = query.Where(m =>
                {
                    if (m.Value is null) return false;
                    var text = Encoding.UTF8.GetString(m.Value);
                    return text.Contains(filter.ValueFilter, StringComparison.OrdinalIgnoreCase);
                });
            }

            var dtos = query.Select(m => new MessageDto
            {
                Topic     = topic,
                Partition = 0,
                Offset    = m.Offset,
                Key       = m.Key,
                Value     = m.Value is not null ? Encoding.UTF8.GetString(m.Value) : null,
                Timestamp = new DateTimeOffset(m.Timestamp, TimeSpan.Zero),
                Headers   = m.Headers?.ToDictionary(kvp => kvp.Key, kvp => kvp.Value)
                            ?? new Dictionary<string, string>(),
            }).ToList();

            return OperationResult<IReadOnlyList<MessageDto>>.Ok(dtos);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read messages from topic {Topic}", topic);
            return OperationResult<IReadOnlyList<MessageDto>>.Fail(
                $"Failed to read messages: {ex.Message}", 500);
        }
    }

    public async Task<OperationResult<bool>> ProduceMessageAsync(
        ProduceMessageViewModel vm, CancellationToken ct = default)
    {
        try
        {
            var message = new StoredMessage
            {
                Key       = vm.Key ?? string.Empty,
                Value     = Encoding.UTF8.GetBytes(vm.Value),
                Headers   = vm.Headers,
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
