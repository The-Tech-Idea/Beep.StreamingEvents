using System;
using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Default implementation of <see cref="IGrpcStreamConfig"/> with sensible defaults
    /// for local development and standard gRPC streaming scenarios.
    /// </summary>
    public sealed class DefaultGrpcStreamConfig : IGrpcStreamConfig
    {
        private readonly string _consumerGroup;
        private readonly GrpcRetryPolicy _retryPolicy;
        private readonly bool _useTls;
        private readonly TimeSpan _keepAliveInterval;
        private readonly TimeSpan _keepAliveTimeout;
        private readonly TimeSpan _deadline;

        /// <summary>
        /// Initializes a new instance with configurable defaults.
        /// </summary>
        /// <param name="consumerGroup">Consumer group identifier. Defaults to "default-group".</param>
        /// <param name="useTls">Whether to use TLS for gRPC channels. Defaults to false (dev-friendly).</param>
        /// <param name="keepAliveInterval">Keep-alive ping interval. Defaults to 30 seconds.</param>
        /// <param name="keepAliveTimeout">Keep-alive timeout. Defaults to 10 seconds.</param>
        /// <param name="deadline">Default call deadline. Defaults to 30 seconds.</param>
        public DefaultGrpcStreamConfig(
            string consumerGroup = "default-group",
            bool useTls = false,
            TimeSpan? keepAliveInterval = null,
            TimeSpan? keepAliveTimeout = null,
            TimeSpan? deadline = null)
        {
            _consumerGroup = consumerGroup ?? throw new ArgumentNullException(nameof(consumerGroup));
            _useTls = useTls;
            _keepAliveInterval = keepAliveInterval ?? TimeSpan.FromSeconds(30);
            _keepAliveTimeout = keepAliveTimeout ?? TimeSpan.FromSeconds(10);
            _deadline = deadline ?? TimeSpan.FromSeconds(30);

            _retryPolicy = new GrpcRetryPolicy
            {
                MaxRetries = 3,
                InitialBackoff = TimeSpan.FromMilliseconds(200),
                MaxBackoff = TimeSpan.FromSeconds(5),
                BackoffMultiplier = 2.0,
                RetryableStatusCodes = new List<int> { 14 /* Unavailable */ }
            };
        }

        /// <inheritdoc />
        public GrpcChannelOptions GetChannelOptions(Uri serviceAddress)
        {
            if (serviceAddress is null) throw new ArgumentNullException(nameof(serviceAddress));

            return new GrpcChannelOptions
            {
                Address = serviceAddress,
                UseTls = _useTls,
                Compression = GrpcCompressionAlgorithm.None,
                MaxReceiveMessageSizeBytes = 4 * 1024 * 1024,  // 4 MB
                MaxSendMessageSizeBytes = 4 * 1024 * 1024,      // 4 MB
                KeepAliveInterval = _keepAliveInterval,
                KeepAliveTimeout = _keepAliveTimeout,
                Deadline = _deadline
            };
        }

        /// <inheritdoc />
        public GrpcRetryPolicy GetRetryPolicy() => _retryPolicy;

        /// <inheritdoc />
        public string GetConsumerGroup() => _consumerGroup;
    }
}
