# Phase 03 - Web Persistence and Runtime Alignment

## Goal

Make the web admin surfaces explicit about what they persist and preserve the full node-config surface for web-managed nodes.

## Work

- [ ] Separate “admin setup persistence” from “stream node runtime setup” in naming, endpoints, and UI copy.
- [ ] Decide whether the local ApiService node runtime should remain appsettings-driven only or gain a managed persistence flow.
- [ ] If local runtime management is added, introduce a dedicated runtime-config store instead of overloading admin setup state.
- [ ] Expand `NodeConfigRecord` round-trip coverage so provider and extension fields survive web edits.
- [ ] Ensure `RecordToConfigFile(...)` rehydrates the same config surface the UI claims to manage.
- [ ] Align node-registration storage backends and admin setup backends so the code comments and actual DI graph match.
- [ ] Add UI messaging that distinguishes registered remote nodes from the local API node runtime.

## Completion Criteria

- Web users can tell whether they are editing admin setup, a registered remote node, or the local API runtime.
- Persisted node configs round-trip without silently dropping extension/provider fields.
- Backend pluggability claims match actual registrations.