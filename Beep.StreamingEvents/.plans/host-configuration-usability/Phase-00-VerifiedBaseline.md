# Phase 00 - Verified Baseline

## Goal

Document the current read paths, write paths, persistence stores, and user-visible ownership boundaries before any behavior changes land.

## Work

- [x] Publish a source-of-truth matrix for console and web configuration inputs.
- [x] Identify every place that constructs `BeepStreamConfigFile`.
- [x] Identify every place that writes `beep-node.json` or equivalent persisted node config.
- [x] Separate three concerns in the docs and code comments: host runtime config, admin/setup config, and node-registration metadata.
- [x] Confirm which config keys are fully round-trippable today and which are reduced to subsets.
- [x] Confirm the effective precedence order and the persistence target for each console flow.

## Completion Criteria

- A single matrix exists that shows read sources, write owners, and precedence.
- Naming is cleaned up enough that “setup”, “node config”, and “runtime config” are no longer conflated in planning docs.

## Key Risks Captured

- Hidden precedence between `./beep-node.json` and `~/.beep/beep-node.json`
- Reduced web node-config model versus the full runtime config surface
- Comments promising JSON-backed admin persistence without a matching `IAdminDbContext` implementation