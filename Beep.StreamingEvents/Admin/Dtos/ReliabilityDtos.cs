using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

// ── DLQ ───────────────────────────────────────────────────────────────────────

public sealed record DlqEntryDto
{
    public string         EntryId            { get; init; } = string.Empty;
    public string         Topic              { get; init; } = string.Empty;
    public string         Payload            { get; init; } = string.Empty;
    public string         ErrorMessage       { get; init; } = string.Empty;
    public DateTimeOffset EnqueuedAt         { get; init; }
    public int            RetryCount         { get; init; }
    public int            OriginalPartition  { get; init; }
    public long           OriginalOffset     { get; init; }
    public string?        ErrorType          { get; init; }
    public DateTimeOffset? LastAttemptAt     { get; init; }
}

// ── Sagas ─────────────────────────────────────────────────────────────────────

public sealed record SagaInstanceDto
{
    public string                        SagaId        { get; init; } = string.Empty;
    public string                        SagaType      { get; init; } = string.Empty;
    public string                        Status        { get; init; } = string.Empty;
    public DateTimeOffset                StartedAt     { get; init; }
    public DateTimeOffset?               CompletedAt   { get; init; }
    public string?                       FailureReason { get; init; }
    public string?                       CurrentStep   { get; init; }
    public IReadOnlyList<SagaStepDto>    Steps         { get; init; } = [];
}

public sealed record SagaStepDto
{
    public string          StepName     { get; init; } = string.Empty;
    public string          Status       { get; init; } = string.Empty;
    public DateTimeOffset? StartedAt    { get; init; }
    public DateTimeOffset? CompletedAt  { get; init; }
    public string?         ErrorMessage { get; init; }
}

// ── Outbox ────────────────────────────────────────────────────────────────────

public sealed record OutboxEntryDto
{
    public string          EntryId       { get; init; } = string.Empty;
    public string          Topic         { get; init; } = string.Empty;
    public string?         Key           { get; init; }
    public string?         Payload       { get; init; }
    public DateTimeOffset  QueuedAt      { get; init; }
    public DateTimeOffset? ScheduledAt   { get; init; }
    public bool            Dispatched    { get; init; }
    public DateTimeOffset? DispatchedAt  { get; init; }
    public int             RetryCount    { get; init; }
    public string          Status        { get; init; } = string.Empty;
}
