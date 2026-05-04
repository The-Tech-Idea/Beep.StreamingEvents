# Phase 03: Connectors

**Feature Area:** Source/Sink Connector Framework, Built-in Connectors
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

The connector framework provides Kafka Connect-style source and sink connectors for integrating external systems. Source connectors poll external systems and write to topics; sink connectors read from topics and write to external systems.

### Key Components
- `IConnectorManager` / `ConnectorManager` (lifecycle management)
- `ISourceConnector` / `ISinkConnector` interfaces
- `ConnectorConfig` / `ConnectorState` / `ConnectorStatus`
- Built-in: HttpWebhookSink, HttpPollSource, FileSystemSource, FileSystemSink
- Background pumps with batching, retry, and offset management

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review ConnectorManager lifecycle (deploy/pause/resume/restart/delete) | Done | - | - | Well-structured state machine |
| 2 | Implement multi-partition sink fan-out | TODO | High | - | P7-01 G-3: currently reads partition 0 only |
| 3 | Implement TasksMax multi-task support | TODO | Medium | - | P7-01 G-4: config ignored, always single task |
| 4 | Add auto-restart from Failed state | TODO | High | - | P7-01 G-2: requires explicit RestartAsync |
| 5 | Wire connector metrics to StreamTelemetryInstrumentation | TODO | High | Phase 07 | P7-01 G-5: no OTel bridge |
| 6 | Add connector health webhook notifications | TODO | Medium | Phase 10 | Alert on degradation/failure |
| 7 | Implement connector offset checkpoint persistence | TODO | Medium | Phase 02 | Currently in-memory only |
| 8 | Add connector configuration validation | TODO | Medium | - | Validate required fields before deploy |
| 9 | Implement connector discovery via assembly scanning | TODO | Low | - | Auto-register [Connector] attributed types |
| 10 | Add Kafka source connector | TODO | Medium | - | Built-in Kafka integration |
| 11 | Add Kafka sink connector | TODO | Medium | - | Built-in Kafka integration |
| 12 | Add database CDC source connector | TODO | Low | - | Change data capture integration |
| 13 | Add integration tests for source connector lifecycle | TODO | High | - | Deploy, poll, batch, error recovery |
| 14 | Add integration tests for sink connector lifecycle | TODO | High | - | Deploy, consume, commit, offset resume |
| 15 | Document connector development guide | TODO | Low | - | ISourceConnector/ISinkConnector implementation |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| P7-01 G-2 | High | No auto-restart from Failed state | ConnectorManager.cs:18 |
| P7-01 G-3 | Medium | Sink connectors read partition 0 only | ConnectorManager.cs:22 |
| P7-01 G-4 | Medium | TasksMax config ignored; single task always | ConnectorManager.cs:25 |
| P7-01 G-5 | High | No OTel bridge for connector metrics | ConnectorManager.cs:27 |

---

## Architecture Notes

- ConnectorManager manages type registry and running instances
- Source pump: PollAsync -> batch -> partition hash -> AppendBatchAsync
- Sink pump: ReadAsync -> PutAsync -> FlushAsync -> CommitOffsetAsync
- Exponential backoff on errors: retryBaseMs * 2^min(errors, maxRetries)
- Failed connectors require explicit RestartAsync (no auto-recovery)
- Offset resume fallback tracked per connector instance

---

## Acceptance Criteria

- [ ] Sink connectors fan-out across all topic partitions
- [ ] TasksMax config honored with parallel task execution
- [ ] Auto-restart from Failed state with configurable backoff
- [ ] Connector metrics emitted through OpenTelemetry
- [ ] Offset checkpoint persistence implemented
- [ ] Integration tests for source and sink lifecycles
- [ ] Connector development guide published
