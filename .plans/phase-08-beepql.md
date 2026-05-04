# Phase 08: BeepQL

**Feature Area:** Query Engine, Materialized Views
**Status:** Planning
**Last Updated:** 2026-05-02

---

## Overview

BeepQL provides a SQL-like query language for streaming data with pull (snapshot) and push (continuous) query modes. It includes materialized view support and execution plan generation.

### Key Components
- `IQueryExecutor` interface
- `QueryModels` (QueryRow, QueryResult, ContinuousQueryInfo, ExecutionPlan)
- `IMaterializedViewAdapter` / `MaterializedViewAdapter<TKey, TValue>`
- Query modes: Pull (one-shot snapshot), Push (continuous streaming)
- Execution plan with cost estimation (Scan, Filter, Project, Aggregate, Window, Join, Sink)

---

## Todo Tracker

| # | Task | Status | Priority | Dependencies | Notes |
|---|---|---|---|---|---|
| 1 | Review BeepQL query models and execution plan | Done | - | - | Well-defined models, executor implementation pending |
| 2 | Implement BeepQL parser | TODO | Critical | - | SQL-like syntax parser |
| 3 | Implement query executor | TODO | Critical | Task 2 | IQueryExecutor implementation |
| 4 | Implement pull query execution | TODO | High | Task 3 | One-shot snapshot queries |
| 5 | Implement push query execution | TODO | High | Task 3 | Continuous streaming queries |
| 6 | Implement materialized view updates | TODO | High | Task 3 | Stream-to-view transformation |
| 7 | Implement window functions | TODO | Medium | Task 3 | Tumbling, hopping, session windows |
| 8 | Implement stream joins | TODO | Medium | Task 3 | Stream-stream and stream-table joins |
| 9 | Implement aggregate functions | TODO | Medium | Task 3 | COUNT, SUM, AVG, MIN, MAX |
| 10 | Add query optimization | TODO | Medium | Task 3 | Execution plan cost-based optimization |
| 11 | Add BeepQL metrics (queries executed, rows processed) | TODO | Low | Phase 07 | Instrument query engine |
| 12 | Add integration tests for pull queries | TODO | High | Task 4 | Snapshot query scenarios |
| 13 | Add integration tests for push queries | TODO | High | Task 5 | Continuous query scenarios |
| 14 | Add integration tests for materialized views | TODO | High | Task 6 | View update scenarios |
| 15 | Document BeepQL syntax and usage guide | TODO | Low | Task 2 | Query language reference |

---

## Known Issues

| ID | Severity | Description | Location |
|---|---|---|---|
| N/A | Critical | Query models exist but parser and executor not implemented | BeepQL/*.cs |

---

## Architecture Notes

- QueryMode enum: Pull (one-shot), Push (continuous)
- QueryResult: ColumnNames, Rows, Mode, ElapsedMs, ErrorMessage, ErrorCode
- ContinuousQueryInfo: QueryId, Name, QueryText, Kind, OutputTopic, CreatedAt, Status
- ExecutionPlan: List of PlanNode with Kind, Description, EstCost
- PlanNodeKind: Scan, Filter, Project, Aggregate, Window, Join, Sink
- MaterializedViewAdapter wraps typed IMaterializedView<TKey, TValue> for non-generic access
- IQueryExecutor interface defined but implementation pending

---

## Acceptance Criteria

- [ ] BeepQL parser implemented for SQL-like syntax
- [ ] Query executor implements IQueryExecutor
- [ ] Pull queries return snapshot results
- [ ] Push queries stream continuous results
- [ ] Materialized views update from stream data
- [ ] Window functions implemented
- [ ] Stream joins implemented
- [ ] Aggregate functions implemented
- [ ] Integration tests for all query types
- [ ] BeepQL syntax and usage guide published
