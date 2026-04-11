# Phase 02 - Console Persistence and UX

## Goal

Make all console configuration flows write the same shape, target the same ownership rules, and explain precedence clearly to the operator.

## Work

- [ ] Replace direct JSON patching in `node config set` with the canonical config writer.
- [ ] Replace ad hoc `storage switch` writes with the same canonical config writer.
- [ ] Fix wizard output so file storage writes `dataDir` instead of a generic connection string field.
- [ ] Reconcile wizard default output path with the runtime precedence order.
- [ ] Add explicit “effective config source” diagnostics to `node config show` and `node status`.
- [ ] Add atomic file writes and safe backup/rollback behavior for console config mutations.
- [ ] Add validation before persistence for provider-specific required keys.
- [ ] Normalize Docker/env generation with the same canonical key model.

## Completion Criteria

- Every console config mutation uses one write service.
- Wizard, one-shot commands, and daemon host no longer disagree on the persisted config shape.
- Operators can tell where the currently effective value came from.