// ───────────────────────────────────────────────────────────────────────
//  Beep.StreamingEvents — Phase 11 · Admin Service — KV Key-Level Admin
//  Partial class for direct key-level reads/writes to KV buckets.
//  Previously co-located with MCP code in StreamingAdminService.Mcp.cs;
//  extracted here so the core library remains free of MCP/AI concerns.
// ───────────────────────────────────────────────────────────────────────

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.KeyValue;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

public sealed partial class StreamingAdminService
{
    // ═══════════════════════════════════════════════════════════════════════════
    //  Phase 11 — KV Key-Level Operations
    //  Used by: REST admin API, CLI, and the MCP kv_get / kv_put / kv_list tools
    //  (the MCP adapter lives in Beep.StreamingEvents.Mcp and calls these through
    //   IStreamingAdminService — no MCP types leak into this project)
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<OperationResult<KvEntryDto>> KvGetAsync(
        string bucketName, string key, CancellationToken ct = default)
    {
        if (_kvBroker is null)
            return OperationResult<KvEntryDto>.Fail("KV store not configured.", 501);

        if (!_kvBuckets.TryGetValue(bucketName, out var config))
            return OperationResult<KvEntryDto>.NotFound($"KV bucket '{bucketName}' not found.");

        var store = new BeepKeyValueStore<object>(_kvBroker, _kvSerializer, config);
        await using (store.ConfigureAwait(false))
        {
            var entry = await store.GetAsync(key, ct).ConfigureAwait(false);

            if (entry is null)
                return OperationResult<KvEntryDto>.NotFound($"Key '{key}' not found in bucket '{bucketName}'.");

            return OperationResult<KvEntryDto>.Ok(new KvEntryDto
            {
                Bucket   = bucketName,
                Key      = key,
                Value    = entry.Value is not null ? JsonSerializer.Serialize(entry.Value) : null,
                Revision = entry.Revision
            });
        }
    }

    public async Task<OperationResult<KvEntryDto>> KvPutAsync(
        string bucketName, string key, string value, CancellationToken ct = default)
    {
        if (_kvBroker is null)
            return OperationResult<KvEntryDto>.Fail("KV store not configured.", 501);

        if (!_kvBuckets.TryGetValue(bucketName, out var config))
            return OperationResult<KvEntryDto>.NotFound($"KV bucket '{bucketName}' not found.");

        object? parsedValue;
        try
        {
            parsedValue = JsonSerializer.Deserialize<object>(value);
        }
        catch
        {
            parsedValue = value; // treat as plain string
        }

        var store = new BeepKeyValueStore<object>(_kvBroker, _kvSerializer, config);
        await using (store.ConfigureAwait(false))
        {
            var entry = await store.PutAsync(key, parsedValue!, ct).ConfigureAwait(false);

            return OperationResult<KvEntryDto>.Ok(new KvEntryDto
            {
                Bucket   = bucketName,
                Key      = key,
                Value    = value,
                Revision = entry.Revision
            });
        }
    }

    public async Task<OperationResult<IReadOnlyList<string>>> KvListKeysAsync(
        string bucketName, CancellationToken ct = default)
    {
        if (_kvBroker is null)
            return OperationResult<IReadOnlyList<string>>.Fail("KV store not configured.", 501);

        if (!_kvBuckets.TryGetValue(bucketName, out var config))
            return OperationResult<IReadOnlyList<string>>.NotFound($"KV bucket '{bucketName}' not found.");

        var store = new BeepKeyValueStore<object>(_kvBroker, _kvSerializer, config);
        await using (store.ConfigureAwait(false))
        {
            var keys = await store.KeysAsync(ct).ConfigureAwait(false);
            return OperationResult<IReadOnlyList<string>>.Ok(keys);
        }
    }
}
