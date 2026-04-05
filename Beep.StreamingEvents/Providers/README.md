# Providers

Provider implementations organized by backend family.

## Structure

```
Providers/
├── InMemory/         # In-memory (volatile) implementations
│   ├── Stores/       # Per-concern store classes
│   └── ...           # Broker adapter, leader election, etc.
├── File/             # File-based append-only log storage
├── SQLite/           # SQLite WAL-mode storage
├── LiteDB/           # LiteDB embedded NoSQL storage
├── Redis/            # (planned) Redis distributed state
├── SqlServer/        # (planned) SQL Server durable stores
└── PostgreSql/       # (planned) PostgreSQL durable stores
```

## Ownership Rules

- Each provider folder contains only persistence/backend mechanics.
- Feature orchestration stays in `Coordinator/`, `Pipeline/`, `Sagas/`, etc.
- Cross-provider adapters stay in `Adapters/Edge|Federation|Tenant`.
- Provider selection is configured via `BeepStreamingOptions` or `.properties` config.

## Adding a New Provider

1. Create `Providers/{ProviderName}/` folder.
2. Implement `IStreamStorageProvider` and/or per-concern stores (`IIdempotencyStore`, `IOutboxStore`, etc.).
3. Register the provider in `BeepStreaming.cs` factory and `BeepStreamConfigFile` parser.
4. Add config keys in `BeepStreamingOptions`.
5. Document in [Docs/StorageProviders.md](../Docs/StorageProviders.md) and keep [Help/storage-providers.html](../../Help/storage-providers.html) aligned.
