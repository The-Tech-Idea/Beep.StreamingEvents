# Phase 12 — Interactive REPL

**Goal**: A persistent interactive shell that accepts abbreviated commands, keeps history,
offers tab-completion, and can run `.beep` script files — making the CLI usable as a
first-class developer workstation tool.

**Estimated effort**: 4 days  
**Prerequisite**: All Phase 0–11 commands registered — the REPL is purely a thin execution
layer on top of the existing `Spectre.Console.Cli` command tree.

---

## Entry Point

```
beep-stream          (no arguments)
beep-stream repl     (explicit)
```

---

## REPL Session Layout

```
╔══════════════════════════════════════════════════════════════╗
║        Beep Streaming Platform  v1.0.0                      ║
║        Node: node-01 (ControllerBroker) | sqlite | ● Up     ║
║        Type 'help' for commands • Tab to complete • Ctrl-C to exit ║
╚══════════════════════════════════════════════════════════════╝

beep> node status
beep> topic list
beep> produce orders.created '{"orderId":"abc"}'
beep> health
```

### Prompt Format

```
beep> 
```

With `--prompt <text>` override (e.g. for scripts that need a known prompt string).

When inside a tenant context (see `use tenant <id>`):
```
beep [tenant-acme]> 
```

---

## Built-in REPL Commands

These are REPL-only meta-commands (not available in headless mode):

| Command | Description |
|---|---|
| `help [<command>]` | List all commands or describe one |
| `help topic` | Show topic sub-command tree |
| `exit` / `quit` / `Ctrl-D` | Exit the REPL |
| `clear` | Clear the screen |
| `history [<n>]` | Show last N history entries (default: 20) |
| `history clear` | Clear session history |
| `!<n>` | Re-run history entry N |
| `use node <nodeId>` | Switch active node context |
| `use tenant <tenantId>` | Set default tenant prefix |
| `use topic <name>` | Set default topic for produce/consume |
| `unuse` | Clear current context |
| `run <file.beep>` | Execute a `.beep` script |
| `edit <file.beep>` | Open a script in `$EDITOR` |
| `set <var> <value>` | Set a session variable |
| `env` | Show all session variables |
| `alias <short> <full>` | Define a command alias |
| `aliases` | List all current aliases |
| `version` | Print platform version info |
| `time <command>` | Run command and print elapsed time |

---

## Tab Completion

Completion triggers on `Tab` at any position:

| Context | Completes |
|---|---|
| First token | All root command verbs (`node`, `topic`, `produce`, …) |
| Second token | Sub-commands for that verb |
| `--topic <Tab>` | All topic names from live API |
| `--group <Tab>` | All consumer group names |
| `--provider <Tab>` | All storage provider IDs |
| `--format <Tab>` | `table`, `json`, `yaml`, `prometheus`, `csv` |
| `produce <name> <Tab>` | Template snippets from `~/.beep/snippets/` |

Implementation: hook `ReadLine.AutoCompleteEvent` (using `ReadLine` NuGet package) or
Spectre's built-in `TextPrompt<T>` with a completion source.

---

## History

- Persisted to `~/.beep/repl_history.txt` (one command per line, UTF-8, max 1000 entries).
- `↑` / `↓` navigates history within session (standard `ReadLine` behaviour).
- `history 10` shows last 10 lines with index numbers.
- `!42` re-executes entry 42 from history.
- Search with `Ctrl-R` (reverse incremental search, if terminal supports it).

---

## Session Variables

```
beep> set DEFAULT_TOPIC orders.created
beep> set RATE 500
beep> produce $DEFAULT_TOPIC '{"x":1}' --rate $RATE 
```

Variables prefixed with `$`. Unknown `$VAR` expands to empty string with a warning.

---

## `.beep` Script Files

Extension: `.beep`. Format: plain text, one command per line.  
Comments: `# comment`.

```bash
# setup.beep — Bootstrap a local dev environment
topic create orders.created --partitions 4
topic create payments.processed --partitions 2
topic create notifications.sent --partitions 1
topic create dead.letters --partitions 1
tenant register tenant-dev --name "Dev Tenant"
produce orders.created --count 1000 --rate 200 --quiet
```

Executed with:
```
beep-stream run setup.beep
```

Or inside REPL:
```
beep> run ./setup.beep
```

Each command runs synchronously, sequentially. On error:
- `--abort-on-error` (default): stop at first failure.
- `--continue-on-error`: log error and continue.

---

## Context Commands

```
beep> use topic orders.created
[topic: orders.created] beep> produce '{"x":1}'   ← topic arguments inferred from context
[topic: orders.created] beep> consume --max 5
[topic: orders.created] beep> unuse
beep> 
```

```
beep> use tenant tenant-acme
[tenant-acme] beep> topic list          ← lists only tenant-acme/... topics
[tenant-acme] beep> produce orders.created '{"y":2}'  ← auto-prefixed to acme/orders.created
[tenant-acme] beep> unuse
```

---

## Welcome Banner

Displayed at startup. Contains:
- Platform version
- Node ID + role + storage provider + status
- Tip of the day (rotated from a static list)
- Quick reference for 5 most common commands

```
╔══════════════════════════════════════════════╗
║  Beep Streaming Platform  v1.0.0             ║
║  Node : node-01  ControllerBroker  ● Up      ║
║  Store: sqlite  | Topics: 5                  ║
╠══════════════════════════════════════════════╣
║  Tip: Use `health --watch` for live status   ║
╠══════════════════════════════════════════════╣
║  help | topic list | node status | health    ║
║  produce <topic> <msg>  |  exit              ║
╚══════════════════════════════════════════════╝
```

---

## Implementation Files

| File | Responsibility |
|---|---|
| `Repl/BeepRepl.cs` | Main REPL loop — `ReadLine`, dispatch, Ctrl-C |
| `Repl/ReplContext.cs` | Active node/tenant/topic context |
| `Repl/ReplHistory.cs` | Persist + load history, `!n` re-run |
| `Repl/ReplVariables.cs` | Session variable store + `$VAR` expansion |
| `Repl/ReplAliases.cs` | `alias`/`aliases` management |
| `Repl/ScriptRunner.cs` | `.beep` file reader + line dispatcher |
| `Repl/TabCompleter.cs` | Dynamic completion source |
| `Repl/WelcomeBanner.cs` | Rendered startup screen |
| `Repl/MetaCommands.cs` | `help`, `clear`, `history`, `exit`, `time`, etc. |

---

## Package Additions

```xml
<PackageReference Include="ReadLine" Version="2.*" />
```

(`ReadLine` provides cross-platform `↑↓` history, `Ctrl-R`, and `Tab` hook on all platforms.)

---

## Deliverables Checklist

- [ ] `Repl/BeepRepl.cs` — main loop
- [ ] `Repl/ReplContext.cs` — `use`/`unuse` logic
- [ ] `Repl/ReplHistory.cs` — persist to `~/.beep/repl_history.txt`
- [ ] `Repl/ReplVariables.cs` — `$VAR` expansion
- [ ] `Repl/ReplAliases.cs`
- [ ] `Repl/ScriptRunner.cs`
- [ ] `Repl/TabCompleter.cs`
- [ ] `Repl/WelcomeBanner.cs`
- [ ] `Repl/MetaCommands.cs`
- [ ] `ReadLine` package added to csproj
- [ ] `run` command registered in `CommandApp` (headless mode: `beep-stream run <file>`)

---

## Acceptance Criteria

1. `beep-stream` (no args) launches the REPL with a welcome banner.
2. `↑` key recalls the previous command within the session.
3. History persists across sessions (survives process restart).
4. `Tab` on `topic ` shows `create list describe ...`.
5. `Tab` on `--topic ` shows all topic names fetched from the live node.
6. `run setup.beep` executes all lines and reports any failures.
7. `use tenant tenant-acme` prefixes all subsequent topic commands with `acme/`.
8. `time node status` prints elapsed time after the output.
9. `help topic create` shows options for that command.
10. Ctrl-D exits cleanly with code 0.
