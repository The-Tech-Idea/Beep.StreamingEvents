# Phase 22 — Encryption (R3)

**Goal**: Manage encryption keys and configure per-topic encryption at rest from the CLI.

**Estimated effort**: 2 days
**Prerequisite**: Phase 0 (DI), Phase 2 (topics). `IStreamingAdminService` Encryption methods
must be available in the engine.

---

## R3 Service Methods Used

From `IStreamingAdminService`:
```csharp
ListEncryptionKeysAsync()                                → IReadOnlyList<string>
GenerateEncryptionKeyAsync(string keyId)                 → bool
RotateEncryptionKeyAsync(string keyId)                   → bool
DeleteEncryptionKeyAsync(string keyId)                   → bool
GetTopicEncryptionConfigAsync(string topic)              → TopicEncryptionConfig
SetTopicEncryptionConfigAsync(string topic, TopicEncryptionConfig config) → bool
```

---

## Command Tree

### Key Management
```
beep-stream encryption key list                       All encryption key IDs
beep-stream encryption key generate <keyId>           Generate a new encryption key
beep-stream encryption key rotate   <keyId>           Rotate an existing key
beep-stream encryption key delete   <keyId>  [--confirm]
```

### Topic Encryption
```
beep-stream encryption topic get <topicName>          Show topic encryption config
beep-stream encryption topic set <topicName> [options] Configure topic encryption
    --enabled <true|false>  --key-id <keyId>  --algorithm <AES-256-GCM>
```

REPL aliases: `encryption key list`, `encryption topic get <topic>`, etc.

---

## Command Details

### `encryption key list`

```
Encryption Keys (3)
┌──────────────────────────────┐
│ Key ID                       │
├──────────────────────────────┤
│ master-key-2026              │
│ orders-key-v2                │
│ audit-key-v1                 │
└──────────────────────────────┘
```

### `encryption key generate <keyId>`

```
beep-stream encryption key generate payments-key-v1

✓ Encryption key 'payments-key-v1' generated (AES-256-GCM)
```

### `encryption key rotate <keyId>`

```
beep-stream encryption key rotate orders-key-v2

✓ Encryption key 'orders-key-v2' rotated — new version active
  ⚠ Topics using this key will re-encrypt on next compaction
```

### `encryption topic get <topicName>`

```
Topic Encryption — orders.created
┌──────────────────┬──────────────────┐
│ Setting          │ Value            │
├──────────────────┼──────────────────┤
│ Enabled          │ ✓ Yes            │
│ Key ID           │ orders-key-v2    │
│ Algorithm        │ AES-256-GCM      │
└──────────────────┴──────────────────┘
```

### `encryption topic set <topicName>`

```
beep-stream encryption topic set orders.created --enabled true --key-id orders-key-v2

✓ Encryption enabled for 'orders.created' using key 'orders-key-v2' (AES-256-GCM)
```

---

## Deliverables

- [ ] `Commands/Encryption/EncryptionKeyListCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyGenerateCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyRotateCommand.cs`
- [ ] `Commands/Encryption/EncryptionKeyDeleteCommand.cs`
- [ ] `Commands/Encryption/EncryptionTopicGetCommand.cs`
- [ ] `Commands/Encryption/EncryptionTopicSetCommand.cs`
- [ ] `Rendering/EncryptionKeyTableRenderer.cs`
- [ ] `Rendering/EncryptionConfigRenderer.cs`
- [ ] Register `encryption` branch in `CommandDispatch.cs`
- [ ] Add tab-completion entries in `TabCompleter.cs`
