# Runtime Bootstrap and Provider Parity Plan

**Date**: 2026-04-07
**Scope**: Single-node bootstrap, provider resolution, runtime dependency wiring, and startup validation
**Fits under**: Phase 02 reliability hardening and Phase 03 architecture cleanup

---

## Goal

Close the gap between the provider/configuration surface the project exposes and the subset of services the runtime actually wires into a running node.

This slice is worth doing because the current bootstrap code advertises a broad per-concern provider model, but only a smaller subset is consumed by the runtime and coordinator constructors. That creates silent downgrade risk, split startup behavior, and weak operator confidence.

---

## Verified Findings

1. `BeepStreamConfigFile.ToStreamingOptions()` maps a wide provider surface into `BeepStreamingOptions`, including checkpoint, event store, saga store, offset seeker, schema registry store, distributed lock, DLQ reprocessor, lag monitor, tenant registry, and snapshot store.
2. `BeepStreamHostConfiguration.Create()` also populates the same provider keys from host configuration, so the public host/config story already promises those knobs.
3. `BeepStreaming.ResolveProviders()` resolves all of those concerns through `IBeepStreamProviderFactory`, so provider packages can already create those instances.
4. `BeepStreamRuntimeFactory.Create(BeepStreamingOptions)` currently uses only storage, serializer, schema registry, idempotency, dead-letter, outbox, leader election, and payload store.
5. `BeepStreaming.BuildCoordinator(...)` also wires only the smaller dependency subset into `EventStreamingCoordinator`.
6. `EventStreamingCoordinator` currently accepts only the reduced dependency set, so several resolved provider instances never reach the running node.
7. `BeepStreaming.CreateFromConfig(...)` uses two bootstrap paths: runtime-factory creation for storage/tiered cases and `CreateInMemory(options)` otherwise, which keeps single-node startup behavior split.
8. `BeepStreamConfigFile.Validate()` validates only `storage.provider` and a few storage-specific or tier-threshold rules, even though the config/options surface exposes many more provider keys.

---

## Problem Statement

The project currently has provider-surface parity problems:

- Config and host bootstrap advertise more provider options than the runtime consumes.
- Startup behavior differs between memory-backed and storage-backed single-node creation.
- Misconfigured provider keys can survive config parsing and option resolution without clear startup diagnostics.
- Future provider work becomes harder because the runtime contract does not clearly define which resolved services are part of the canonical node runtime.

---

## Fix Work

- [ ] Unify single-node bootstrap behind one canonical runtime path.
  - Remove or minimize the divergence between `BeepStreaming.CreateFromConfig(...)`, `CreateInMemory(...)`, `CreateWithStorage(...)`, and `BeepStreamRuntimeFactory.Create(...)`.
  - Make one code path responsible for constructing node runtime dependencies regardless of whether storage is memory, file, or tiered.

- [ ] Define explicit runtime dependency ownership instead of silently dropping resolved providers.
  - Decide which provider-backed services belong inside `EventStreamingCoordinator`, which belong on `BeepStreamingNode`, and which belong on a separate runtime service bundle.
  - Stop resolving provider concerns that the runtime cannot consume yet, or wire them in properly.

- [ ] Add startup-time parity checks for resolved providers.
  - Detect when `BeepStreamingOptions` contains configured or resolved services that are not part of the active runtime composition.
  - Fail fast or emit a single clear startup warning instead of silently ignoring those dependencies.

- [ ] Expand `BeepStreamConfigFile.Validate()` to cover the full provider-name surface.
  - Validate all `*.provider` keys, not just `storage.provider`.
  - Validate per-provider required settings when a non-memory provider is selected.
  - Validate tier-provider completeness, such as provider/bucket/base-path combinations.

---

## Enhancement Work

- [ ] Introduce a first-class runtime dependency model.
  - Consider a `BeepStreamRuntimeServices` or similar object that groups optional runtime services beyond the minimal coordinator constructor.
  - Keep `BeepStreamRuntime` as the canonical handoff object for hosts instead of forcing callers to infer runtime composition from scattered options.

- [ ] Publish effective provider diagnostics from the runtime, not only from config names.
  - Extend diagnostics beyond `GetEffectiveProviderMap(...)` so hosts can inspect the actual resolved runtime composition.
  - Distinguish configured provider names from instantiated services and from defaulted in-memory fallbacks.

- [ ] Add bootstrap parity tests for memory, file, and mixed per-concern provider scenarios.
  - Verify that each configured provider concern is either consumed, intentionally rejected, or explicitly warned.
  - Add coverage for host-config creation, config-file creation, and direct options-based creation.

---

## Suggested Execution Order

1. Document the canonical runtime composition contract.
2. Unify the single-node bootstrap path.
3. Extend runtime wiring or trim unsupported provider resolution.
4. Add config validation and startup diagnostics.
5. Add bootstrap parity tests.
6. Update docs and examples to match the final contract.

---

## Primary Files

- [BeepStreamConfigFile.cs](../../BeepStreamConfigFile.cs)
- [BeepStreamHostConfiguration.cs](../../BeepStreamHostConfiguration.cs)
- [BeepStreamingOptions.cs](../../BeepStreamingOptions.cs)
- [BeepStreaming.cs](../../BeepStreaming.cs)
- [BeepStreamRuntimeFactory.cs](../../BeepStreamRuntimeFactory.cs)
- [IBeepStreamProviderFactory.cs](../../IBeepStreamProviderFactory.cs)
- [EventStreamingCoordinator.cs](../../Coordinator/EventStreamingCoordinator.cs)
- [BeepStreamingNode.cs](../../Engine/BeepStreamingNode.cs)
- [StreamingHealthAggregator.cs](../../Health/StreamingHealthAggregator.cs)

---

## Test Impact

- Add focused tests for config validation coverage on the full provider surface.
- Add runtime bootstrap tests that compare `CreateFromConfig`, host-config-driven creation, `CreateInMemory`, and `CreateWithStorage` results.
- Add provider-factory tests that assert resolved services are either wired or rejected deliberately.

---

## Exit Criteria

- The single-node runtime is built through one canonical composition path.
- Every provider concern exposed by config/options is either wired into the runtime contract or rejected explicitly.
- Startup diagnostics make provider fallback or provider omission visible.
- Config validation covers the actual public provider surface.
- Tests prove parity across the supported bootstrap entry points.
