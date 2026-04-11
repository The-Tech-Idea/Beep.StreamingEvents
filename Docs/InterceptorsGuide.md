---
help_file: interceptors.html
---

# Beep Streaming — Interceptors Guide

## Overview

Interceptors are middleware that run in the producer and/or consumer pipeline. They can transform, enrich, validate, or filter events before they reach the broker or handler.

Built-in interceptors:

| Interceptor | Purpose | Pipeline |
|-------------|---------|----------|
| **ClaimCheck** | Offloads large payloads to external store | Producer + Consumer |
| **Schema Validation** | Validates event payload against registered schema | Producer |
| **Tenant Isolation** | Stamps and validates `x-tenant-id` header | Producer + Consumer |
| **W3C Trace Context** | Propagates distributed trace headers | Producer + Consumer |
| **Correlation ID** | Auto-generates `CorrelationId` if missing | Producer |
| **Telemetry** | Records metrics (publish count, latency) | Producer + Consumer |

---

## Folder Ownership Rules

Use this ownership map to keep contributions aligned with the architecture split:

| Folder | Owns | Does Not Own |
|---|---|---|
| `Interceptors/` | Cross-provider middleware policies (claim-check, schema, tenant isolation, trace propagation, circuit-breaker) | Provider persistence mechanics, store implementations |
| `Adapters/Edge` | Edge transport integration (gRPC/edge stream adapters, channel pools, probes) | Storage provider internals |
| `Adapters/Federation` | Cross-broker and federation routing wrappers | Provider-specific storage logic |
| `Adapters/Tenant` | Tenant-aware adapter wrappers and topic resolution policies | Tenant state persistence engines |
| `Pipeline/` | Runtime execution flow (managed consumer, worker pool, backpressure, retry routing, dispatch queue, outbox dispatch) | Provider storage internals |
| `Reactive/` | Reactive bridges and operators over stream APIs | Broker/provider persistence |
| `Replay/` | Replay orchestration and replay control behavior | Storage engine implementation details |
| `Sagas/` | Saga orchestration and process-state behavior | Raw provider persistence implementations |
| `Sentinel/` | Runtime guards/sentinels (for example claim-check safety checks) | Orchestration-wide policy ownership and storage internals |
| `Providers/{Provider}/Adapters` | Provider-bound adapter implementations | Cross-provider middleware policy |
| `Providers/{Provider}/Stores` | Provider-specific stores (`idempotency`, `outbox`, `dlq`, `checkpoint`, etc.) | Feature orchestration |

---

## 1. Interceptor Interface

```csharp
// Producer interceptor
public interface IProducerInterceptor
{
    int Order { get; }

    Task OnBeforePublishAsync(
        IStreamInterceptorContext context, CancellationToken ct);

    Task OnAfterPublishAsync(
        IStreamInterceptorContext context, PublishResult result, CancellationToken ct);
}

// Consumer interceptor
public interface IConsumerInterceptor
{
    int Order { get; }

    Task OnBeforeHandleAsync(
        IStreamInterceptorContext context, CancellationToken ct);

    Task OnAfterHandleAsync(
        IStreamInterceptorContext context, EventProcessingResult result, CancellationToken ct);
}
```

---

## 2. ClaimCheck Interceptor

Large payloads (e.g., images, documents) are replaced with a reference token. The consumer retrieves the payload from the external store on consumption.

### Configuration

```csharp
var pipelineBuilder = new StreamPipelineBuilder(coordinator);
pipelineBuilder.UseClaimCheck(
    new InMemoryPayloadStore(),
    thresholdBytes: 256_000,       // 256 KB
    ttl: TimeSpan.FromHours(24),
    enableAutoDelete: true);
```

### From Properties

```properties
interceptor.claim_check.enabled=true
interceptor.claim_check.threshold.bytes=256000
interceptor.claim_check.ttl=24h
interceptor.claim_check.auto.delete=true
```

### How It Works

1. **Publish**: If `payload.Length > threshold`, store payload in `IPayloadStore`, replace with token
2. **Consume**: If envelope has claim-check header, retrieve payload from store, rehydrate

---

## 3. Schema Validation Interceptor

Validates outgoing events against a registered JSON schema before publishing.

```csharp
var registry = new InMemorySchemaRegistry();
await registry.RegisterSchemaAsync("OrderPlaced", version: 1, schemaJson);

// Schema validation runs automatically if the registry is configured
```

### Linter (CI/Dev-Time)

Use `StreamSchemaLinter` to validate topic descriptors at build time:

```csharp
var linter = new StreamSchemaLinter(registry);
var results = coordinator.ValidateTopics(linter, topicDescriptors);
// Block on any LintSeverity.Error findings
```

---

## 4. Tenant Isolation Interceptor

Ensures multi-tenant data isolation by stamping `x-tenant-id` into the event headers on publish and validating it on consume.

```csharp
var pipelineBuilder = new StreamPipelineBuilder(coordinator);
pipelineBuilder.UseTenantIsolation(new InMemoryTenantRegistry());
```

---

## 5. W3C Trace Context

Propagates `traceparent` and `tracestate` headers for OpenTelemetry-compatible distributed tracing.

Enabled automatically when the interceptor stack includes W3C context propagation. Works with `StreamTelemetryInstrumentation.Source` activity source.

---

## 6. Interceptor Composition

Chain multiple interceptors in order. The pipeline processes them sequentially:

```csharp
var builder = new StreamPipelineBuilder(coordinator);

// Order matters: outermost first
builder.UseTenantIsolation(tenantRegistry);  // 1st: stamp tenant
builder.UseClaimCheck(payloadStore);          // 2nd: offload large payloads
// Schema, correlation, and W3C interceptors can also be added

var pipeline = builder.Build();
```

### Composition Order (Recommended)

1. Tenant isolation (security boundary)
2. Schema validation (contract enforcement)
3. Correlation ID (traceability)
4. W3C trace context (distributed tracing)
5. Claim check (payload management)
6. Telemetry (metrics collection)

---

## 7. Custom Interceptors

Implement `IProducerInterceptor` and/or `IConsumerInterceptor`:

```csharp
public class AuditInterceptor : IProducerInterceptor
{
    public int Order => 40;

    public Task OnBeforePublishAsync(
        IStreamInterceptorContext context, CancellationToken ct)
    {
        // Add audit header
        context.Headers["x-audit-user"] = Environment.UserName;
        context.Headers["x-audit-time"] = DateTimeOffset.UtcNow.ToString("O");
        return Task.CompletedTask;
    }

    public Task OnAfterPublishAsync(
        IStreamInterceptorContext context, PublishResult result, CancellationToken ct)
        => Task.CompletedTask;
}

var pipelineBuilder = new StreamPipelineBuilder(coordinator);
pipelineBuilder.UseProducerInterceptor(new AuditInterceptor());
```

---

## 8. Related Examples

- `ClaimCheckExample.cs` — Claim check interceptor demo
- `SchemaRegistryExample.cs` — Schema validation demo
- `InterceptorCompositionExample.cs` — Full interceptor stack
- `SchemaLinterExample.cs` — CI/dev-time schema linting

## 9. Related Documentation

- [PipelineGuide.md](PipelineGuide.md) — Consumer pipeline
- [TelemetryGuide.md](TelemetryGuide.md) — Telemetry instrumentation
- [ConfigurationReference.md](ConfigurationReference.md) — Config properties
