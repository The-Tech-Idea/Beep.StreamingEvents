using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe in-memory implementation of <see cref="ITenantStreamRegistry"/>.
    /// Uses a <see cref="ConcurrentDictionary{TKey,TValue}"/> for tenant contexts and an
    /// unbounded <see cref="Channel{T}"/> to fan-out lifecycle events to all stream subscribers.
    /// </summary>
    public sealed class InMemoryTenantRegistry : ITenantStreamRegistry
    {
        private readonly ConcurrentDictionary<string, TenantStreamContext> _tenants
            = new(StringComparer.OrdinalIgnoreCase);

        // Unbounded — lifecycle events are lightweight and infrequent.
        private readonly Channel<TenantStreamEvent> _events
            = Channel.CreateUnbounded<TenantStreamEvent>(
                new UnboundedChannelOptions { SingleWriter = false, AllowSynchronousContinuations = false });

        // ── Registration ──────────────────────────────────────────────────────

        public Task RegisterAsync(TenantStreamContext context, CancellationToken ct = default)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));

            // Idempotent: do not overwrite an existing registration.
            if (_tenants.TryAdd(context.TenantId, context))
            {
                Emit(new TenantStreamEvent
                {
                    TenantId  = context.TenantId,
                    EventType = TenantStreamEvent.Types.Registered,
                    Detail    = context.TenantName
                });
            }
            return Task.CompletedTask;
        }

        // ── Queries ───────────────────────────────────────────────────────────

        public Task<TenantStreamContext?> GetAsync(string tenantId, CancellationToken ct = default)
            => Task.FromResult(_tenants.TryGetValue(tenantId, out var ctx) ? ctx : null);

        public Task<IReadOnlyList<TenantStreamContext>> ListActiveAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<TenantStreamContext>>(
                _tenants.Values.Where(t => t.IsActive).ToList());

        public Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken ct = default)
            => Task.FromResult(_tenants.TryGetValue(tenantId, out var ctx) && ctx.IsActive);

        // ── Lifecycle ─────────────────────────────────────────────────────────

        public Task SuspendAsync(string tenantId, string reason, CancellationToken ct = default)
        {
            if (_tenants.TryGetValue(tenantId, out var ctx))
            {
                ctx.IsActive        = false;
                ctx.SuspendedAt     = DateTimeOffset.UtcNow;
                ctx.SuspensionReason = reason;
                Emit(new TenantStreamEvent
                {
                    TenantId  = tenantId,
                    EventType = TenantStreamEvent.Types.Suspended,
                    Detail    = reason
                });
            }
            return Task.CompletedTask;
        }

        public Task ActivateAsync(string tenantId, CancellationToken ct = default)
        {
            if (_tenants.TryGetValue(tenantId, out var ctx))
            {
                ctx.IsActive         = true;
                ctx.SuspendedAt      = null;
                ctx.SuspensionReason = null;
                Emit(new TenantStreamEvent
                {
                    TenantId  = tenantId,
                    EventType = TenantStreamEvent.Types.Activated
                });
            }
            return Task.CompletedTask;
        }

        public Task RetireAsync(string tenantId, CancellationToken ct = default)
        {
            if (_tenants.TryRemove(tenantId, out _))
            {
                Emit(new TenantStreamEvent
                {
                    TenantId  = tenantId,
                    EventType = TenantStreamEvent.Types.Retired
                });
            }
            return Task.CompletedTask;
        }

        // ── Event stream ──────────────────────────────────────────────────────

        public async IAsyncEnumerable<TenantStreamEvent> StreamLifecycleEventsAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            await foreach (var evt in _events.Reader.ReadAllAsync(ct).ConfigureAwait(false))
                yield return evt;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private void Emit(TenantStreamEvent evt)
            => _events.Writer.TryWrite(evt);
    }
}
