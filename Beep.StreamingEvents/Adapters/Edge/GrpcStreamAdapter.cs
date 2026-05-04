using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// <see cref="IBrokerAdapter"/> implementation that communicates with a Beep Streaming Service
    /// over gRPC using raw <c>byte[]</c> frames (no proto codegen required).
    /// <para>
    /// Wire format: each gRPC frame carries a JSON-serialised DTO; payload bytes are transported
    /// as Base64 within the JSON envelope so that arbitrary binary data is supported.
    /// </para>
    /// </summary>
    /// <remarks>
    /// <para><b>P7-02 G-9 – Batch over unary:</b> <see cref="PublishBatchAsync"/> iterates and
    /// issues one unary <c>Publish</c> call per message.  For high-throughput scenarios a
    /// client-streaming or bidirectional gRPC method should be used instead.</para>
    /// </remarks>
    public sealed class GrpcStreamAdapter : IBrokerAdapter, IAsyncDisposable
    {
        // ── Wire DTOs ─────────────────────────────────────────────────────────

        private sealed class PublishFrame
        {
            [JsonPropertyName("topic")]          public string  Topic          { get; init; }
            [JsonPropertyName("eventId")]        public string  EventId        { get; init; }
            [JsonPropertyName("idempotencyKey")] public string? IdempotencyKey { get; init; }
            [JsonPropertyName("partitionKey")]   public string? PartitionKey   { get; init; }
            [JsonPropertyName("contentType")]    public string? ContentType    { get; init; }
            [JsonPropertyName("payload")]        public string? PayloadBase64  { get; init; }
            [JsonPropertyName("headers")]        public Dictionary<string, string> Headers { get; init; } = new();
        }

        private sealed class PublishResponse
        {
            [JsonPropertyName("success")]   public bool   Success   { get; init; }
            [JsonPropertyName("eventId")]   public string EventId   { get; init; }
            [JsonPropertyName("partition")] public int    Partition { get; init; }
            [JsonPropertyName("offset")]    public long   Offset    { get; init; }
            [JsonPropertyName("error")]     public string? Error    { get; init; }
        }

        private sealed class SubscribeFrame
        {
            [JsonPropertyName("topic")]           public string Topic           { get; init; }
            [JsonPropertyName("consumerGroupId")] public string ConsumerGroupId { get; init; }
            [JsonPropertyName("autoCommit")]      public bool   AutoCommit      { get; init; }
            [JsonPropertyName("maxConcurrency")]  public int    MaxConcurrency  { get; init; }
        }

        private sealed class MessageFrame
        {
            [JsonPropertyName("topic")]       public string  Topic       { get; init; }
            [JsonPropertyName("partition")]   public int     Partition   { get; init; }
            [JsonPropertyName("offset")]      public long    Offset      { get; init; }
            [JsonPropertyName("eventId")]     public string  EventId     { get; init; }
            [JsonPropertyName("payload")]     public string? PayloadBase64 { get; init; }
            [JsonPropertyName("contentType")] public string? ContentType { get; init; }
            [JsonPropertyName("headers")]     public Dictionary<string, string> Headers { get; init; } = new();
        }

        private sealed class AckFrame
        {
            [JsonPropertyName("topic")]     public string Topic     { get; init; }
            [JsonPropertyName("partition")] public int    Partition { get; init; }
            [JsonPropertyName("offset")]    public long   Offset    { get; init; }
            [JsonPropertyName("requeue")]   public bool   Requeue   { get; init; }
        }

        private sealed class TopicRequest
        {
            [JsonPropertyName("topic")]             public string  Topic             { get; init; }
            [JsonPropertyName("partitionCount")]    public int?    PartitionCount    { get; init; }
            [JsonPropertyName("replicationFactor")] public int?    ReplicationFactor { get; init; }
            [JsonPropertyName("retentionPolicy")]   public string? RetentionPolicy   { get; init; }
        }

        private sealed class BoolResponse
        {
            [JsonPropertyName("result")] public bool Result { get; init; }
        }

        // A value type we attach as AckHandle in yielded BrokerMessages.
        private readonly record struct AckHandle(string Topic, int Partition, long Offset);

        // ── gRPC method descriptors ───────────────────────────────────────────

        private const string ServiceName = "theteachidea.beep.streaming.v1.StreamService";

        private static readonly Marshaller<byte[]> _byteMarshaller =
            Marshallers.Create(serializer: b => b, deserializer: b => b);

        private static readonly Method<byte[], byte[]> _publishMethod =
            new(MethodType.Unary,           ServiceName, "Publish",      _byteMarshaller, _byteMarshaller);
        private static readonly Method<byte[], byte[]> _subscribeMethod =
            new(MethodType.ServerStreaming, ServiceName, "Subscribe",    _byteMarshaller, _byteMarshaller);
        private static readonly Method<byte[], byte[]> _ackMethod =
            new(MethodType.Unary,           ServiceName, "Ack",          _byteMarshaller, _byteMarshaller);
        private static readonly Method<byte[], byte[]> _nackMethod =
            new(MethodType.Unary,           ServiceName, "Nack",         _byteMarshaller, _byteMarshaller);
        private static readonly Method<byte[], byte[]> _topicExistsMethod =
            new(MethodType.Unary,           ServiceName, "TopicExists",  _byteMarshaller, _byteMarshaller);
        private static readonly Method<byte[], byte[]> _ensureTopicMethod =
            new(MethodType.Unary,           ServiceName, "EnsureTopic",  _byteMarshaller, _byteMarshaller);
        private static readonly Method<byte[], byte[]> _deleteTopicMethod =
            new(MethodType.Unary,           ServiceName, "DeleteTopic",  _byteMarshaller, _byteMarshaller);

        private static readonly JsonSerializerOptions _jsonOpts = new()
        {
            PropertyNamingPolicy        = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition      = JsonIgnoreCondition.WhenWritingNull,
            PropertyNameCaseInsensitive = true
        };

        // ── Fields ────────────────────────────────────────────────────────────

        private readonly Uri              _serverAddress;
        private readonly IGrpcChannelPool _channelPool;
        private readonly ILogger<GrpcStreamAdapter>? _logger;
        private readonly Func<Method<byte[], byte[]>, byte[], CancellationToken, Task<byte[]>>? _unaryInvoker;

        // ── Constructor ───────────────────────────────────────────────────────

        /// <param name="serverAddress">gRPC service endpoint.</param>
        /// <param name="channelPool">Channel pool; <see cref="DefaultGrpcChannelPool"/> is the default implementation.</param>
        public GrpcStreamAdapter(
            Uri serverAddress,
            IGrpcChannelPool channelPool,
            ILogger<GrpcStreamAdapter>? logger = null,
            Func<Method<byte[], byte[]>, byte[], CancellationToken, Task<byte[]>>? unaryInvoker = null)
        {
            _serverAddress = serverAddress ?? throw new ArgumentNullException(nameof(serverAddress));
            _channelPool   = channelPool   ?? throw new ArgumentNullException(nameof(channelPool));
            _logger = logger;
            _unaryInvoker = unaryInvoker;
        }

        // ── IBrokerAdapter ────────────────────────────────────────────────────

        public string BrokerType => "grpc";

        public async Task<PublishResult> PublishAsync(
            BrokerPublishRequest request, CancellationToken ct = default)
        {
            var frame = new PublishFrame
            {
                Topic          = request.Topic,
                EventId        = request.EventId,
                IdempotencyKey = request.IdempotencyKey,
                PartitionKey   = request.PartitionKey,
                ContentType    = request.ContentType,
                PayloadBase64  = EncodePayload(request.PayloadBytes),
                Headers        = ToDictionary(request.Headers)
            };

            var requestBytes  = JsonSerializer.SerializeToUtf8Bytes(frame, _jsonOpts);
            var responseBytes = await InvokeUnaryAsync(_publishMethod, requestBytes, ct).ConfigureAwait(false);
            var response      = Deserialize<PublishResponse>(responseBytes, "Publish");

            return response?.Success == true
                ? PublishResult.Ok(response.EventId ?? request.EventId)
                : PublishResult.Fail(request.EventId, response?.Error ?? "Unknown gRPC error");
        }

        public async Task<IReadOnlyList<PublishResult>> PublishBatchAsync(
            IEnumerable<BrokerPublishRequest> requests, CancellationToken ct = default)
        {
            var results = new List<PublishResult>();
            foreach (var req in requests)
                results.Add(await PublishAsync(req, ct).ConfigureAwait(false));
            return results;
        }

        public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(
            BrokerSubscribeRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var subRequest = new SubscribeFrame
            {
                Topic           = request.Topic,
                ConsumerGroupId = request.ConsumerGroupId,
                AutoCommit      = request.AutoCommit,
                MaxConcurrency  = request.MaxConcurrency
            };

            var requestBytes = JsonSerializer.SerializeToUtf8Bytes(subRequest, _jsonOpts);
            var channel      = GetChannel();
            var invoker      = channel.CreateCallInvoker();
            var callOpts     = new CallOptions(cancellationToken: cancellationToken);

            var call = invoker.AsyncServerStreamingCall(_subscribeMethod, null, callOpts, requestBytes);

            await foreach (var frameBytes in call.ResponseStream
                               .ReadAllAsync(cancellationToken)
                               .ConfigureAwait(false))
            {
                var frame = Deserialize<MessageFrame>(frameBytes, "Subscribe");
                if (frame is null) continue;

                yield return new BrokerMessage
                {
                    Topic        = frame.Topic,
                    Partition    = frame.Partition,
                    Offset       = frame.Offset,
                    EventId      = frame.EventId,
                    PayloadBytes = DecodePayload(frame.PayloadBase64),
                    ContentType  = frame.ContentType,
                    Headers      = frame.Headers,
                    AckHandle    = new AckHandle(frame.Topic, frame.Partition, frame.Offset)
                };
            }
        }

        public async Task AckAsync(BrokerAckRequest request, CancellationToken ct = default)
        {
            var frame = new AckFrame
            {
                Topic     = request.Topic,
                Partition = request.Partition,
                Offset    = request.Offset,
                Requeue   = false
            };
            await InvokeUnaryAsync(_ackMethod,
                JsonSerializer.SerializeToUtf8Bytes(frame, _jsonOpts), ct).ConfigureAwait(false);
        }

        public async Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken ct = default)
        {
            var frame = new AckFrame
            {
                Topic     = request.Topic,
                Partition = request.Partition,
                Offset    = request.Offset,
                Requeue   = requeue
            };
            await InvokeUnaryAsync(_nackMethod,
                JsonSerializer.SerializeToUtf8Bytes(frame, _jsonOpts), ct).ConfigureAwait(false);
        }

        public async Task<bool> TopicExistsAsync(string topic, CancellationToken ct = default)
        {
            var req        = new TopicRequest { Topic = topic };
            var respBytes  = await InvokeUnaryAsync(_topicExistsMethod,
                JsonSerializer.SerializeToUtf8Bytes(req, _jsonOpts), ct).ConfigureAwait(false);
            var response   = Deserialize<BoolResponse>(respBytes, "TopicExists");
            return response is { Result: true };
        }

        public async Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken ct = default)
        {
            var req = new TopicRequest
            {
                Topic             = descriptor.TopicName,
                PartitionCount    = descriptor.PartitionCount,
                ReplicationFactor = descriptor.ReplicationFactor,
                RetentionPolicy   = descriptor.RetentionPolicy
            };
            await InvokeUnaryAsync(_ensureTopicMethod,
                JsonSerializer.SerializeToUtf8Bytes(req, _jsonOpts), ct).ConfigureAwait(false);
        }

        public async Task DeleteTopicAsync(string topic, CancellationToken ct = default)
        {
            var req = new TopicRequest { Topic = topic };
            await InvokeUnaryAsync(_deleteTopicMethod,
                JsonSerializer.SerializeToUtf8Bytes(req, _jsonOpts), ct).ConfigureAwait(false);
        }

        public async Task ConnectAsync(CancellationToken ct = default)
            => await GetChannel().ConnectAsync(ct).ConfigureAwait(false);

        public Task DisconnectAsync(CancellationToken ct = default)
        {
            _channelPool.ReleaseChannel(_serverAddress);
            return Task.CompletedTask;
        }

        // ── IAsyncDisposable ──────────────────────────────────────────────────

        public async ValueTask DisposeAsync()
        {
            await _channelPool.ShutdownAsync().ConfigureAwait(false);
            if (_channelPool is IAsyncDisposable asyncDisp)
                await asyncDisp.DisposeAsync().ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private GrpcChannel GetChannel()
            => (GrpcChannel)_channelPool.GetOrCreateChannel(_serverAddress);

        private async Task<byte[]> InvokeUnaryAsync(
            Method<byte[], byte[]> method, byte[] requestBytes, CancellationToken ct)
        {
            if (_unaryInvoker is not null)
                return await _unaryInvoker(method, requestBytes, ct).ConfigureAwait(false);

            var invoker  = GetChannel().CreateCallInvoker();
            var callOpts = new CallOptions(cancellationToken: ct);
            return await invoker.AsyncUnaryCall(method, null, callOpts, requestBytes)
                                .ResponseAsync.ConfigureAwait(false);
        }

        private T? Deserialize<T>(byte[]? bytes, string operation) where T : class
        {
            if (bytes is not { Length: > 0 }) return null;
            try
            {
                return JsonSerializer.Deserialize<T>(bytes, _jsonOpts);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "gRPC adapter received an invalid {ResponseType} payload during {Operation} from {Address}",
                    typeof(T).Name,
                    operation,
                    _serverAddress);
                return null;
            }
        }

        private static string? EncodePayload(byte[]? bytes)
            => bytes is { Length: > 0 } ? Convert.ToBase64String(bytes) : null;

        private static byte[]? DecodePayload(string? base64)
            => base64 is { Length: > 0 } ? Convert.FromBase64String(base64) : null;

        private static Dictionary<string, string> ToDictionary(
            IReadOnlyDictionary<string, string>? src)
        {
            if (src is null) return new Dictionary<string, string>();
            var dict = new Dictionary<string, string>(src.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in src) dict[kvp.Key] = kvp.Value;
            return dict;
        }
    }
}
