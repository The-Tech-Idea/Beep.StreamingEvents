using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Net.Client;
using TheTechIdea.Beep.StreamandEvents;

// Alias to avoid name collisions with the Beep model class of the same name.
using NetGrpcChannelOptions = Grpc.Net.Client.GrpcChannelOptions;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Simple <see cref="IGrpcChannelPool"/> backed by a <see cref="ConcurrentDictionary{TKey,TValue}"/>.
    /// Channels are created on demand and reused for the lifetime of the pool.
    /// </summary>
    public sealed class DefaultGrpcChannelPool : IGrpcChannelPool, IAsyncDisposable
    {
        private readonly IGrpcStreamConfig _config;
        private readonly ConcurrentDictionary<string, GrpcChannel> _channels
            = new(StringComparer.OrdinalIgnoreCase);

        public DefaultGrpcChannelPool(IGrpcStreamConfig config)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        // ── IGrpcChannelPool ──────────────────────────────────────────────────

        /// <inheritdoc />
        /// <remarks>Returns <see cref="GrpcChannel"/> cast as <see cref="object"/>
        /// so the interface remains free of gRPC SDK references.</remarks>
        public object GetOrCreateChannel(Uri address)
        {
            ArgumentNullException.ThrowIfNull(address);
            return _channels.GetOrAdd(address.ToString(), _ => BuildChannel(address));
        }

        /// <inheritdoc />
        /// <remarks>No-op — channels are kept alive for reuse. Call <see cref="ShutdownAsync"/> to
        /// release all connections at once.</remarks>
        public void ReleaseChannel(Uri address) { }

        /// <inheritdoc />
        public async Task ShutdownAsync(CancellationToken ct = default)
        {
            foreach (var kvp in _channels)
            {
                try { await kvp.Value.ShutdownAsync().WaitAsync(ct).ConfigureAwait(false); }
                catch { /* best-effort shutdown */ }
            }
            _channels.Clear();
        }

        /// <inheritdoc />
        public async Task<bool> HealthCheckAsync(Uri address, CancellationToken ct = default)
        {
            try
            {
                var channel = (GrpcChannel)GetOrCreateChannel(address);
                await channel.ConnectAsync(ct).ConfigureAwait(false);
                return true;
            }
            catch { return false; }
        }

        // ── IAsyncDisposable ──────────────────────────────────────────────────

        public async ValueTask DisposeAsync()
            => await ShutdownAsync().ConfigureAwait(false);

        // ── Helpers ───────────────────────────────────────────────────────────

        private GrpcChannel BuildChannel(Uri address)
        {
            var opts = _config.GetChannelOptions(address);

            var httpHandler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback =
                    opts.UseTls ? HttpClientHandler.DangerousAcceptAnyServerCertificateValidator : null
            };

            if (opts.ClientCertificate != null)
                httpHandler.ClientCertificates.Add(opts.ClientCertificate);

            var grpcOpts = new NetGrpcChannelOptions
            {
                HttpHandler            = httpHandler,
                MaxReceiveMessageSize  = opts.MaxReceiveMessageSizeBytes,
                MaxSendMessageSize     = opts.MaxSendMessageSizeBytes
            };

            return GrpcChannel.ForAddress(address, grpcOpts);
        }
    }
}
