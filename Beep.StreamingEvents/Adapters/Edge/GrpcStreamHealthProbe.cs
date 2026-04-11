using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// <see cref="IStreamHealthProbe"/> implementation that delegates connectivity checks
    /// to the <see cref="IGrpcChannelPool"/>.
    /// </summary>
    public sealed class GrpcStreamHealthProbe : IStreamHealthProbe
    {
        private readonly IGrpcChannelPool _channelPool;
        private readonly Uri              _serviceAddress;
        private readonly ILogger<GrpcStreamHealthProbe>? _logger;

        /// <param name="channelPool">Pool that owns the channels to probe.</param>
        /// <param name="serviceAddress">gRPC endpoint to test.</param>
        public GrpcStreamHealthProbe(
            IGrpcChannelPool channelPool,
            Uri serviceAddress,
            ILogger<GrpcStreamHealthProbe>? logger = null)
        {
            _channelPool    = channelPool    ?? throw new ArgumentNullException(nameof(channelPool));
            _serviceAddress = serviceAddress ?? throw new ArgumentNullException(nameof(serviceAddress));
            _logger = logger;
        }

        /// <inheritdoc />
        public async Task<StreamHealthReport> CheckAsync(
            string            topic,
            string            consumerGroup,
            CancellationToken ct = default)
        {
            bool reachable;

            try
            {
                reachable = await _channelPool
                    .HealthCheckAsync(_serviceAddress, ct)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "gRPC stream health probe failed for {Address}",
                    _serviceAddress);
                reachable = false;
            }

            return new StreamHealthReport
            {
                Topic         = topic,
                ConsumerGroup = consumerGroup,
                Status        = reachable
                                ? StreamHealthStatus.Healthy
                                : StreamHealthStatus.Unhealthy,
                Issues        = reachable
                                ? Array.Empty<string>()
                                : new[] { $"gRPC endpoint {_serviceAddress} is unreachable." }
            };
        }
    }
}
