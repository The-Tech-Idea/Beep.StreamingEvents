# Phase 07: Telemetry

**Feature Area:** OpenTelemetry Instrumentation, Metrics, Tracing
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The telemetry system provides OpenTelemetry instrumentation using .NET's built-in System.Diagnostics APIs. It includes distributed tracing, metrics collection, and consumer lag monitoring.

### Key Components
- `StreamTelemetryInstrumentation` (static OTel instrumentation surface)
- ActivitySource for distributed tracing (publish/consume spans)
- Meter for metrics (counters, histograms, observable gauges)
- `MetricHistoryStore` (metric history tracking)
- `StreamLineageTracker` (event lineage tracking)
- Consumer lag gauge integration

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review StreamTelemetryInstrumentation metrics and activities | Done | - | - | Comprehensive OTel surface |
| 2 | Wire publish latency histogram to producer path | TODO | High | Phase 01 | StreamTelemetryInstrumentation.PublishLatency |
| 3 | Wire handler duration histogram to consumer path | TODO | High | Phase 01 | StreamTelemetryInstrumentation.HandlerDuration |
| 4 | Wire end-to-end latency histogram | TODO | High | Phase 01 | Producer timestamp to consumer handler start |
| 5 | Wire connector metrics to OTel | TODO | High | Phase 03 | P7-01 G-5: recordsProcessed, recordsFailed |
| 6 | Wire saga metrics to OTel | TODO | Medium | Phase 04 | Started, completed, compensated, failed |
| 7 | Wire scheduler metrics to OTel | TODO | Medium | Phase 05 | Scheduled, delivered, failed, cancelled |
| 8 | Wire rate limiting metrics to OTel | TODO | Medium | Phase 06 | Throttled, rejected, allowed |
| 9 | Implement consumer lag gauge registration | TODO | High | - | RegisterLagGauge with IConsumerLagMonitor |
| 10 | Add custom metric export configuration | TODO | Low | - | Support custom OTel exporters |
| 11 | Implement metric alerting thresholds | TODO | Medium | Phase 10 | Alert on metric threshold breaches |
| 12 | Add StreamLineageTracker integration | TODO | Medium | - | Track event flow through system |
| 13 | Add integration tests for telemetry emission | TODO | High | - | Verify metrics and spans emitted correctly |
| 14 | Document telemetry integration guide | TODO | Low | - | OTel SDK setup, custom metrics |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| P7-01 G-5 | High | No OTel bridge for connector metrics | ConnectorManager.cs:27 |

---

## Architecture Notes

- ActivitySource: "TheTechIdea.Beep.Streaming" with version "1.0.0"
- Meter: "beep.streaming" with version "1.0.0"
- Counters: MessagesPublished, MessagesConsumed, MessagesFailed, MessagesDeadLettered, MessagesRetried, MessagesDuplicate, CircuitBreakerTripped, SchemaValidationFailed, MessagesThrottled
- Histograms: HandlerDuration, PublishLatency, EndToEndLatency
- Observable Gauge: beep.streaming.consumer.lag (registered via RegisterLagGauge)
- Trace context propagation via traceparent header
- No external OTel packages required; uses System.Diagnostics only

---

## Acceptance Criteria

- [ ] Publish latency histogram wired to producer path
- [ ] Handler duration histogram wired to consumer path
- [ ] End-to-end latency tracking implemented
- [ ] Connector metrics emitted through OTel
- [ ] Saga metrics emitted through OTel
- [ ] Scheduler metrics emitted through OTel
- [ ] Rate limiting metrics emitted through OTel
- [ ] Consumer lag gauge registered and functional
- [ ] Integration tests for telemetry emission
- [ ] Telemetry integration guide published
