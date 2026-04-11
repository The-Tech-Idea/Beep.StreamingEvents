# Phase 01 - Canonical Config Model

## Goal

Define one canonical writable configuration model that matches the shared host bootstrap instead of keeping separate wizard, CLI patch, and reduced admin shapes.

## Work

- [x] Decide the canonical persisted schema for node/runtime configuration.
- [x] Decide whether the canonical file stays JSON-host-native, `.properties`, or a dual-format model with one authoritative internal representation.
- [x] Introduce a dedicated mapper/service for translating between persisted documents and `BeepStreamConfigFile`.
- [x] Define which aliases are read-only legacy compatibility and which keys are the preferred write shape.
- [x] Define a version marker for persisted config documents.
- [x] Define how extension/provider-specific keys are preserved losslessly.

## Completion Criteria

- New console and web write paths can target one contract.
- The contract can represent provider-backed runtime concerns beyond the current minimal node record.
- Backward-compatibility behavior is documented instead of implied.