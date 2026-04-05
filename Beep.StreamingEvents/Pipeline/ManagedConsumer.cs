using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// A fully managed consumer that integrates the coordinator's subscribe path with
    /// <see cref="ConsumerWorkerPool{T}"/> for bounded concurrency,
    /// <see cref="BackpressureController"/> for flow control, and
    /// <see cref="RetryTopicRouter"/> for failure routing.
    /// <para>
    /// Build with <see cref="ManagedConsumerBuilder{T}"/> via
    /// <c>coordinator.CreateManagedConsumer&lt;T&gt;("topic").WithWorkerPool(8).Build()</c>.
    /// </para>
    /// </summary>
    public sealed class ManagedConsumer<T> : IDisposable
    {
        private readonly ManagedConsumerRuntime<T> _runtime;

        internal ManagedConsumer(
            IBrokerAdapter broker,
            IEventSerializer serializer,
            string topic,
            string consumerGroup,
            Func<ReceivedEvent<T>, CancellationToken, Task> handler,
            int concurrency,
            int queueCapacity,
            BackpressureController backpressure,
            RetryTopicRouter retryRouter)
        {
            _runtime = new ManagedConsumerRuntime<T>(
                broker,
                serializer,
                topic,
                consumerGroup,
                handler,
                concurrency,
                queueCapacity,
                backpressure,
                retryRouter);
        }

        /// <summary>Starts the consume loop and worker pool.</summary>
        public void Start() => _runtime.Start();

        /// <summary>Stops the consumer gracefully: cancels the loop, drains the pool.</summary>
        public Task StopAsync(CancellationToken cancellationToken = default) =>
            _runtime.StopAsync(cancellationToken);

        public void Dispose() => _runtime.Dispose();
    }

    /// <summary>
    /// Fluent builder for <see cref="ManagedConsumer{T}"/>.
    /// </summary>
    public sealed class ManagedConsumerBuilder<T>
    {
        private readonly IBrokerAdapter _broker;
        private readonly IEventSerializer _serializer;
        private readonly string _topic;
        private readonly string _consumerGroup;

        private int _concurrency = 4;
        private int _queueCapacity = 1024;
        private int _highWatermark = 800;
        private int _lowWatermark = 400;
        private bool _useBackpressure;
        private RetryTopicConfig _retryConfig;
        private Func<ReceivedEvent<T>, CancellationToken, Task> _handler;

        internal ManagedConsumerBuilder(
            IBrokerAdapter broker,
            IEventSerializer serializer,
            string topic,
            string consumerGroup)
        {
            _broker = broker;
            _serializer = serializer;
            _topic = topic;
            _consumerGroup = consumerGroup;
        }

        /// <summary>Configures the worker pool concurrency and queue capacity.</summary>
        public ManagedConsumerBuilder<T> WithWorkerPool(int maxConcurrency = 4, int queueCapacity = 1024)
        {
            _concurrency = maxConcurrency;
            _queueCapacity = queueCapacity;
            return this;
        }

        /// <summary>Enables dynamic backpressure control.</summary>
        public ManagedConsumerBuilder<T> WithBackpressure(int highWatermark = 800, int lowWatermark = 400)
        {
            _useBackpressure = true;
            _highWatermark = highWatermark;
            _lowWatermark = lowWatermark;
            return this;
        }

        /// <summary>Configures retry topic routing for failed events.</summary>
        public ManagedConsumerBuilder<T> WithRetryRouter(RetryTopicConfig retryConfig)
        {
            _retryConfig = retryConfig;
            return this;
        }

        /// <summary>Sets the event handler. Required before calling <see cref="Build"/>.</summary>
        public ManagedConsumerBuilder<T> WithHandler(Func<ReceivedEvent<T>, CancellationToken, Task> handler)
        {
            _handler = handler;
            return this;
        }

        /// <summary>Builds and returns the <see cref="ManagedConsumer{T}"/>.
        /// Call <see cref="ManagedConsumer{T}.Start"/> to begin consuming.</summary>
        public ManagedConsumer<T> Build()
        {
            if (_handler == null)
                throw new InvalidOperationException("Handler must be set via WithHandler() before calling Build().");

            var backpressure = _useBackpressure
                ? new BackpressureController(_highWatermark, _lowWatermark)
                : null;

            var retryRouter = _retryConfig != null
                ? new RetryTopicRouter(_retryConfig, _broker, _serializer)
                : null;

            return new ManagedConsumer<T>(
                _broker,
                _serializer,
                _topic,
                _consumerGroup,
                _handler,
                _concurrency,
                _queueCapacity,
                backpressure,
                retryRouter);
        }
    }
}
