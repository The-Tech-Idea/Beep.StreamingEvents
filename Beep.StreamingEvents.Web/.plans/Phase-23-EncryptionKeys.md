# Phase 23 — Encryption Keys

> **Goal**: Admin pages for managing encryption keys — create, rotate, revoke keys and
> configure per-topic encryption settings (at-rest and in-transit).  
> **Reference**: AWS KMS Console / Azure Key Vault / HashiCorp Vault Secrets UI.  
> **Depends on**: Phase 02 (API), Phase 03 (State), Phase 05 (Topics), Phase 13 (Security).

---

## Core DTOs (from `TheTechIdea.Beep.StreamandEvents.Admin.Dtos`)

| DTO | Description |
|-----|-------------|
| `EncryptionKeyDto` | Id, name, algorithm, status (Active/Rotating/Revoked/Expired), created, expires, version |
| `KeyRotateDto` | Key id, new algorithm (optional), expiry (optional) |
| `TopicEncryptionConfigDto` | Topic name, encryption enabled, key id, algorithm, at-rest, in-transit |

## Admin Methods (IStreamingAdminService)

**Key Lifecycle:**
- `ListEncryptionKeysAsync(ct)` / `GetEncryptionKeyAsync(id, ct)`
- `CreateEncryptionKeyAsync(dto, ct)` → `OperationResult<EncryptionKeyDto>`
- `RotateEncryptionKeyAsync(dto, ct)` → `OperationResult<EncryptionKeyDto>`
- `RevokeEncryptionKeyAsync(id, ct)`
- `DeleteEncryptionKeyAsync(id, ct)`

**Per-Topic Encryption:**
- `ListTopicEncryptionConfigsAsync(ct)` / `GetTopicEncryptionConfigAsync(topic, ct)`
- `SetTopicEncryptionConfigAsync(dto, ct)`
- `RemoveTopicEncryptionConfigAsync(topic, ct)`

---

## UI Wireframe

```
Encryption Keys
══════════════════════════════════════
[Keys] [Per-Topic Config]   ← Tab nav

Keys
────────────────────────────────────────────
Name              Algorithm   Status     Version  Expires          Actions
primary-aes256    AES-256-GCM Active     v3       2026-01-01       [Rotate] [⋮]
backup-aes256     AES-256-GCM Active     v1       2026-06-01       [Rotate] [⋮]
legacy-aes128     AES-128-GCM Revoked    v2       2025-01-01       [⋮]
                                                   [+ Generate Key]

─── Key: primary-aes256 ────────────────────
  Status: ● Active       Algorithm: AES-256-GCM
  Version: v3            Created: 2024-07-01
  Expires: 2026-01-01    Topics Using: 12
  [Rotate]  [Revoke]  [Delete]

Per-Topic Encryption Config
────────────────────────────────────────────
Topic           Encryption   Key              At-Rest  In-Transit  Actions
orders          ✅ Enabled    primary-aes256   ✅       ✅          [Edit] [Remove]
events          ✅ Enabled    primary-aes256   ✅       ❌          [Edit] [Remove]
logs            ❌ Disabled   —                —        —           [Enable]
notifications   ✅ Enabled    backup-aes256    ✅       ✅          [Edit] [Remove]
                                                     [+ Configure Topic]
```

---

## TODO Checklist

### 23-A — Encryption Keys Page

**Folder**: `Components/Pages/Encryption/`

#### `EncryptionKeysPage.razor`
- [ ] `@page "/encryption"`
- [ ] `MudTabs`: Keys, Per-Topic Config

#### `EncryptionKeysPage.razor.cs`
- [ ] `IState<EncryptionState>`, `IDispatcher`
- [ ] `OnInitializedAsync` → dispatch `LoadEncryptionKeysAction`

---

### 23-B — Key Management

#### `EncryptionKeyList.razor`
- [ ] `MudTable`: Name, Algorithm, Status chip, Version, Expires, Actions
- [ ] Status chips: Active (green), Rotating (blue pulse), Revoked (red), Expired (grey)
- [ ] `[+ Generate Key]` → `GenerateKeyDialog`
- [ ] `[Rotate]` → `RotateKeyDialog`
- [ ] `[Revoke]` → confirm dialog with warning about affected topics
- [ ] Click row → key detail view

#### `EncryptionKeyDetail.razor`
- [ ] Properties card: Status, Algorithm, Version, Created, Expires
- [ ] Topics-using count (linked to Per-Topic tab filtered)
- [ ] Action buttons: `[Rotate]` / `[Revoke]` / `[Delete]`
- [ ] Version history list

---

### 23-C — Generate Key Dialog

#### `GenerateKeyDialog.razor`
- [ ] `MudDialog`
- [ ] Name (required, unique)
- [ ] Algorithm selector: AES-256-GCM (default), AES-128-GCM, ChaCha20-Poly1305
- [ ] Expiry date picker (optional, default: 1 year)
- [ ] `[Cancel]` / `[Generate]`

---

### 23-D — Rotate Key Dialog

#### `RotateKeyDialog.razor`
- [ ] `MudDialog`
- [ ] Current key info (read-only): name, algorithm, version
- [ ] New algorithm (optional override)
- [ ] New expiry (optional override)
- [ ] Warning: "All topics using this key will be re-encrypted"
- [ ] `[Cancel]` / `[Rotate]`

---

### 23-E — Per-Topic Encryption Config

#### `TopicEncryptionList.razor`
- [ ] `MudTable`: Topic, Encryption (enabled/disabled), Key, At-Rest, In-Transit, Actions
- [ ] `[Enable]` for unconfigured topics → `TopicEncryptionDialog`
- [ ] `[Edit]` → same dialog in edit mode
- [ ] `[Remove]` → confirm dialog (disables encryption)
- [ ] `[+ Configure Topic]` → `TopicEncryptionDialog`

#### `TopicEncryptionDialog.razor`
- [ ] `MudDialog`
- [ ] Topic selector (from existing topics, or typed)
- [ ] Key selector (from active keys only)
- [ ] Toggles: At-Rest encryption, In-Transit encryption
- [ ] `[Cancel]` / `[Save]`

---

### 23-F — API Endpoints (ApiService)

#### `EncryptionEndpoints.cs` (partial)

**Key endpoints:**
- [ ] `GET    /api/encryption/keys`               → `admin.ListEncryptionKeysAsync(ct)`
- [ ] `GET    /api/encryption/keys/{id}`            → `admin.GetEncryptionKeyAsync(id, ct)`
- [ ] `POST   /api/encryption/keys`               → `admin.CreateEncryptionKeyAsync(dto, ct)`
- [ ] `POST   /api/encryption/keys/{id}/rotate`    → `admin.RotateEncryptionKeyAsync(dto, ct)`
- [ ] `POST   /api/encryption/keys/{id}/revoke`    → `admin.RevokeEncryptionKeyAsync(id, ct)`
- [ ] `DELETE /api/encryption/keys/{id}`            → `admin.DeleteEncryptionKeyAsync(id, ct)`

**Per-topic config:**
- [ ] `GET    /api/encryption/topics`               → `admin.ListTopicEncryptionConfigsAsync(ct)`
- [ ] `GET    /api/encryption/topics/{topic}`        → `admin.GetTopicEncryptionConfigAsync(topic, ct)`
- [ ] `PUT    /api/encryption/topics/{topic}`        → `admin.SetTopicEncryptionConfigAsync(dto, ct)`
- [ ] `DELETE /api/encryption/topics/{topic}`        → `admin.RemoveTopicEncryptionConfigAsync(topic, ct)`
- [ ] All endpoints return `OperationResult<T>`

---

### 23-G — Fluxor State (Web.Web)

**Folder**: `Store/Encryption/`

#### `EncryptionState.cs`
- [ ] `record EncryptionState(ImmutableList<EncryptionKeyDto> Keys, EncryptionKeyDto? SelectedKey, ImmutableList<TopicEncryptionConfigDto> TopicConfigs, bool IsLoading, string? Error)`

#### `EncryptionActions.cs`, `EncryptionReducers.cs`, `EncryptionEffects.cs`
#### `IEncryptionApiClient.cs` + `EncryptionApiClient.cs`

---

### 23-H — Form Models (Web.Web)

**Folder**: `Models/Encryption/`

- [ ] `GenerateKeyFormModel.cs` — `Name`, `Algorithm`, `ExpiresAt`
- [ ] `RotateKeyFormModel.cs` — `KeyId`, `NewAlgorithm`, `NewExpiresAt`
- [ ] `TopicEncryptionFormModel.cs` — `TopicName`, `KeyId`, `AtRest`, `InTransit`

---

## File Checklist

```
Beep.StreamingEvents.Web.Web/
  Components/Pages/Encryption/
    EncryptionKeysPage.razor / .razor.cs
    EncryptionKeyList.razor / EncryptionKeyDetail.razor
    GenerateKeyDialog.razor / RotateKeyDialog.razor
    TopicEncryptionList.razor / TopicEncryptionDialog.razor
  Store/Encryption/
    EncryptionState.cs / EncryptionFeature.cs / EncryptionActions.cs
    EncryptionReducers.cs / EncryptionEffects.cs
    IEncryptionApiClient.cs / EncryptionApiClient.cs
  Models/Encryption/
    GenerateKeyFormModel.cs / RotateKeyFormModel.cs / TopicEncryptionFormModel.cs

Beep.StreamingEvents.Web.ApiService/
  Endpoints/
    EncryptionEndpoints.cs
```

---

*← [Phase 22 — Functions](Phase-22-Functions.md) | End of Plan →*
