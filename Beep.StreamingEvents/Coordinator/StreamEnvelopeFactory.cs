using System;

namespace TheTechIdea.Beep.StreamandEvents;

internal static class StreamEnvelopeFactory
{
    public static EventEnvelope<TPayload> Deserialize<TPayload>(
        BrokerMessage message,
        IEventSerializer serializer,
        string? fallbackEventType = null)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(serializer);

        var payload = serializer.Deserialize<TPayload>(message.PayloadBytes);
        return Create(message, payload, fallbackEventType);
    }

    public static EventEnvelope<TPayload> Create<TPayload>(
        BrokerMessage message,
        TPayload? payload,
        string? fallbackEventType = null)
    {
        ArgumentNullException.ThrowIfNull(message);

        string? GetHeader(string key) =>
            message.Headers?.TryGetValue(key, out var value) == true ? value : null;

        var headers = new EventHeaders();
        if (message.Headers != null)
        {
            foreach (var kvp in message.Headers)
                headers.Set(kvp.Key, kvp.Value);
        }

        return new EventEnvelope<TPayload>
        {
            EventId = message.EventId ?? Guid.NewGuid().ToString(),
            EventType = GetHeader(StreamHeaderNames.EventType) ?? fallbackEventType,
            CorrelationId = GetHeader(StreamHeaderNames.CorrelationId),
            CausationId = GetHeader(StreamHeaderNames.CausationId),
            SchemaId = GetHeader(StreamHeaderNames.SchemaId),
            Source = GetHeader(StreamHeaderNames.PublisherService),
            IdempotencyKey = GetHeader(StreamHeaderNames.IdempotencyKey),
            Topic = message.Topic,
            Payload = payload,
            SequenceNumber = message.Offset,
            Headers = headers
        };
    }
}