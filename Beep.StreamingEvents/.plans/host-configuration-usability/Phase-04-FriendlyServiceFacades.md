# Phase 04 - Friendly Service Facades

## Goal

Add a consistent operator-facing layer above the current core services so console and web flows do not need to compose low-level service contracts directly.

## Work

- [ ] Define a small set of orchestration-focused facade interfaces for storage admin, tenant lifecycle, alerts, backup/restore, and migration.
- [ ] Standardize result envelopes across those facades.
- [ ] Standardize progress reporting across those facades.
- [ ] Replace raw `Dictionary<string, string>` configuration blobs with typed request models where possible.
- [ ] Add validation summaries and actionable error categories instead of raw strings only.
- [ ] Keep the current low-level services available for advanced/internal callers.

## Completion Criteria

- Console and web features can depend on consistent facade contracts.
- The service layer becomes easier to document and safer for beginner-facing workflows.

## Candidate Facade Areas

- Storage move / backup / restore
- Tenant lifecycle orchestration
- Alert rule lifecycle and channel setup
- Local-node provisioning and runtime profile application