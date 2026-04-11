# Runtime Configuration Guide

This guide is the source of truth for node runtime configuration ownership, precedence, beginner profiles, and troubleshooting across the core runtime, the console app, and the web admin shell.

## Ownership

There are three different persisted configuration surfaces in this repo. They are related, but they do not own the same thing.

| Surface | Owns | Does not own | Main writers |
|---|---|---|---|
| Local node runtime config | The actual node-config consumed at host startup | Admin auth/setup state, registered remote-node metadata | Console `init`, `node config set`, `storage switch`, web Local Runtime page |
| Registered remote-node records | Admin-managed metadata and persisted node config for remote nodes | The ApiService host's own runtime file | Web cluster node registration and edit flows |
| Admin setup persistence | Admin provider choice, admin account bootstrap, auth configuration, audit/auth data | Streaming runtime provider/role/HTTP/cluster settings | Web setup wizard |

The important rule is simple:

- The local ApiService runtime is managed through the Local Runtime page and the shared `INodeRuntimeProfileFacade`.
- Registered nodes are managed through the cluster node registration/edit surfaces.
- Admin setup only configures the admin shell itself.

## Host Precedence

For the console host, later sources override earlier ones.

1. `./beep-node.json`
2. `~/.beep/beep-node.json`
3. `/etc/beep/beep-node.json` on non-Windows hosts
4. `BEEP_*` environment variables
5. command-line arguments

This matters because a config change can be correct and still appear to do nothing if a later source overrides it.

The console `node config show` and `node status` commands surface the effective source layers. The web Local Runtime page shows the effective source list when multiple files were merged.

## Default Write Targets

By default, the console guided and one-shot mutation commands write the user-level node config path:

- `~/.beep/beep-node.json`

That default lines up with the later-wins precedence order above. If you choose a custom output path, the console warns when it diverges from the default precedence-aware location.

The web Local Runtime page writes the local ApiService node-config path exposed through the shared runtime-profile facade.

## Canonical Persisted Contract

The canonical writable model is `BeepStreamConfigFile`.

- `BeepStreamConfigFile` is the authoritative internal representation.
- The preferred persisted node-file format is host-facing JSON written by `SaveJson(...)` and `SaveJsonAsync(...)`.
- `.properties` remains a supported engine/input dialect and import path, but it is not the preferred persisted node-runtime write target for console or web management flows.
- Canonical JSON now includes a top-level `configVersion` marker. Files without that marker are treated as pre-versioned compatibility files and should be re-saved.
- Preferred engine keys are dot-separated canonical keys such as `storage.provider`, `storage.file.data.dir`, and `cluster.replication.factor`.
- Host-facing JSON persists a friendly node-config shape with sections like `nodeId`, `storageProvider`, `storage.file.dataDir`, `cluster.replicationFactor`, and `http.health`.
- Provider-specific or extension fields that are not part of the structured friendly JSON are preserved under the `properties` bag.

Use the canonical keys inside the `properties` bag. Legacy aliases may still load, but they should be treated as compatibility inputs rather than the preferred write shape.

### Preferred Write Shape Versus Legacy Aliases

| Concern | Preferred write shape | Read-only compatibility examples |
|---|---|---|
| File provider path | `storage.file.data.dir` | `storage.file.connectionString`, `storage:file:dataDir` |
| SQL-style provider connection | `storage.<provider>.connection.string` | `storage:<provider>:connectionString` |
| Replication factor | `cluster.replication.factor` | `cluster.replicationFactor` |
| Metrics port | `node.metrics.port` plus `http.port` projection in host JSON | `metricsPort` |

Compatibility aliases still load so existing files do not break, but new writes should persist the canonical dotted keys or the canonical host-facing JSON fields emitted by `BeepStreamConfigFile.ToJson()`.

## Beginner Profiles

The shared guided starter-profile catalog currently exposes four intents:

| Profile | Use it when | Default shape |
|---|---|---|
| `local-quickstart` | You want the fastest local node with minimal setup | in-memory storage, local HTTP, no cluster |
| `durable-local` | You want a single local node that persists data on disk | file storage, local HTTP, no cluster |
| `small-team-cluster` | You want a small real cluster with durable shared storage | clustered runtime, replication factor 2, durable provider defaults |
| `existing-remote-cluster` | You are joining an already-running cluster | cluster enabled, seed entry expected, minimal local bootstrap |

These starter profiles are shared between the console `init` flow and the web Local Runtime page.

### Advanced Handoff

The guided layer is not a separate persistence model.

- A starter profile produces a canonical `NodeRuntimeProfileDefinition`.
- The generated profile can be previewed before save.
- After that point, advanced edits continue against the same canonical runtime configuration.

In practice, guided mode is a safe front door, not a forked config system.

## Legacy Shape Warnings

The runtime still accepts a small set of compatibility shapes so older console-generated files do not fail silently.

Current migration warnings focus on:

- legacy property aliases inside the JSON `properties` bag, such as `storage:file:dataDir` instead of `storage.file.data.dir`
- the old file-provider field `storage.file.connectionString`, which is migrated at load time to `storage.file.data.dir`

When these shapes are encountered:

- the config is normalized at load time
- the console inspection commands surface a warning
- the shared runtime-profile facade surfaces the same warning to the web Local Runtime page

Re-save the file once to persist the canonical shape and remove the warning.

## Troubleshooting

### My config change did not take effect

Check these in order:

1. Run `beep-stream node config show` and inspect `effectiveSources` or the rendered source table.
2. Confirm you changed the winning file, not an earlier file that is being shadowed.
3. Check whether a `BEEP_*` environment variable or CLI argument is overriding the persisted value.
4. If the change affects runtime wiring such as storage provider, HTTP port, or cluster settings, restart the node.

### The web admin shell changed a node, but the ApiService host did not change

You likely edited a registered remote node record, not the local ApiService runtime config. Use the Local Runtime page for the host's own node-config file.

### The setup wizard changed persistence, but the runtime provider did not change

Admin setup persistence configures the admin shell backend and auth/bootstrap state. It does not change the streaming runtime provider.

### I still have an old file-provider connection string in my node-config

That old shape is migrated on load to `storage.file.data.dir`, but it is only a compatibility path. Re-save the config so the file persists the canonical field.

## Related Docs

- [Docs/RuntimeBootstrap.md](RuntimeBootstrap.md)
- [Docs/ConfigurationReference.md](ConfigurationReference.md)
- [Docs/AdminSetup.md](AdminSetup.md)