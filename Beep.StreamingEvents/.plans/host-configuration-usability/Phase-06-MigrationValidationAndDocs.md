# Phase 06 - Migration, Validation, and Docs

## Goal

Ship the new configuration and usability model safely by validating legacy inputs, migrating older shapes, and documenting the final behavior clearly.

## Work

- [x] Add config-shape detection and migration warnings for legacy console files.
- [x] Add migration helpers for reduced web node-config records where possible.
- [x] Add end-to-end validation for canonical config writes and reloads.
- [x] Add tests for precedence, round-trip fidelity, and backend parity.
- [x] Add docs for effective config precedence and persistence ownership.
- [x] Add docs for beginner profiles and advanced-mode escape hatches.
- [x] Add operator troubleshooting guidance for “why didn’t my config change take effect?” scenarios.

## Completion Criteria

- Legacy users can transition without silent breakage.
- The final configuration story is documented in one place and matches behavior.