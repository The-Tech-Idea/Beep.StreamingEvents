using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.RateLimiting;

namespace TheTechIdea.Beep.StreamandEvents.Interceptors;

/// <summary>
/// Producer interceptor that enforces publish-side rate limits.
/// Runs after tenant validation and schema checks (Order = -80).
/// </summary>
/// <remarks>
/// <para><b>R3-P5-04 AR-6 — byteCount resolution:</b> Byte-rate limiting requires
/// <c>context.Metadata["payloadBytes"]</c> (cast to <c>byte[]</c>) to be populated
/// by the coordinator <em>before</em> interceptors run. If absent, <c>byteCount</c>
/// defaults to 0, which disables byte-rate limiting without diagnostic.</para>
/// <para><b>R3-P5-04 AR-1 — throttle counter:</b> On deny the interceptor increments
/// <c>MessagesThrottled</c> in <see cref="StreamTelemetryInstrumentation"/>.</para>
/// </remarks>
public sealed class RateLimitingProducerInterceptor : IProducerInterceptor
{
    private readonly IStreamRateLimiter _limiter;

    public RateLimitingProducerInterceptor(IStreamRateLimiter limiter)
    {
        _limiter = limiter ?? throw new ArgumentNullException(nameof(limiter));
    }

    public int Order => -80;

    public async Task OnBeforePublishAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
    {
        var clientId = ResolveClientId(context);
        var topic    = ResolveTopic(context);

        // Estimate byte count from serialized payload stored in metadata
        long byteCount = 0;
        if (context.Metadata.TryGetValue("payloadBytes", out var pbObj) && pbObj is byte[] pb)
            byteCount = pb.Length;

        var result = await _limiter.TryAcquireAsync(clientId, topic, 1, byteCount, cancellationToken)
            .ConfigureAwait(false);

        if (!result.Allowed)
        {
            context.Headers[StreamHeaderNames.RateLimitRetryAfterMs] = ((long)result.RetryAfter.TotalMilliseconds).ToString();
            StreamTelemetryInstrumentation.MessagesThrottled.Add(1,
                StreamTelemetryInstrumentation.TopicTags(topic));
            throw new RateLimitExceededException(clientId, topic, result.RetryAfter);
        }

        context.Headers[StreamHeaderNames.RateLimitRemaining] = result.RemainingTokens.ToString();
    }

    public Task OnAfterPublishAsync(IStreamInterceptorContext context, PublishResult result, CancellationToken cancellationToken)
        => Task.CompletedTask;

    private static string ResolveClientId(IStreamInterceptorContext ctx)
    {
        if (ctx.Metadata.TryGetValue("clientId", out var v) && v is string s && s.Length > 0) return s;
        if (ctx.Metadata.TryGetValue("tenantId", out v) && v is string t && t.Length > 0) return t;
        return "__default__";
    }

    private static string ResolveTopic(IStreamInterceptorContext ctx)
    {
        if (ctx.Metadata.TryGetValue("topic", out var v) && v is string s && s.Length > 0) return s;
        if (ctx.Headers.TryGetValue("x-topic", out var h)) return h;
        return "*";
    }
}

/// <summary>
/// Consumer interceptor that enforces consume-side rate limits.
/// Runs after tenant validation (Order = -80).
/// </summary>
/// <remarks>
/// <para><b>R3-P5-04 AR-6:</b> Same <c>payloadBytes</c> resolution contract as
/// <see cref="RateLimitingProducerInterceptor"/>.</para>
/// <para><b>R3-P5-04 I-8:</b> A deny throws <see cref="RateLimitExceededException"/>,
/// causing nack → immediate broker redelivery. No pause or delay-prefetch mechanism
/// exists; the broker's own <c>MaxDeliveryCount</c> (if configured) is the backstop.</para>
/// </remarks>
public sealed class RateLimitingConsumerInterceptor : IConsumerInterceptor
{
    private readonly IStreamRateLimiter _limiter;

    public RateLimitingConsumerInterceptor(IStreamRateLimiter limiter)
    {
        _limiter = limiter ?? throw new ArgumentNullException(nameof(limiter));
    }

    public int Order => -80;

    public async Task OnBeforeHandleAsync(IStreamInterceptorContext context, CancellationToken cancellationToken)
    {
        var clientId = ResolveClientId(context);
        var topic    = ResolveTopic(context);

        long byteCount = 0;
        if (context.Metadata.TryGetValue("payloadBytes", out var pbObj) && pbObj is byte[] pb)
            byteCount = pb.Length;

        var result = await _limiter.TryAcquireAsync(clientId, topic, 1, byteCount, cancellationToken)
            .ConfigureAwait(false);

        if (!result.Allowed)
        {
            // Consumer-side: set nack hint so the message is redelivered after the retry window
            context.Headers[StreamHeaderNames.RateLimitRetryAfterMs] = ((long)result.RetryAfter.TotalMilliseconds).ToString();
            StreamTelemetryInstrumentation.MessagesThrottled.Add(1,
                StreamTelemetryInstrumentation.TopicTags(topic));
            throw new RateLimitExceededException(clientId, topic, result.RetryAfter);
        }
    }

    public Task OnAfterHandleAsync(IStreamInterceptorContext context, EventProcessingResult result, CancellationToken cancellationToken)
        => Task.CompletedTask;

    private static string ResolveClientId(IStreamInterceptorContext ctx)
    {
        if (ctx.Metadata.TryGetValue("clientId", out var v) && v is string s && s.Length > 0) return s;
        if (ctx.Metadata.TryGetValue("tenantId", out v) && v is string t && t.Length > 0) return t;
        return "__default__";
    }

    private static string ResolveTopic(IStreamInterceptorContext ctx)
    {
        if (ctx.Metadata.TryGetValue("topic", out var v) && v is string s && s.Length > 0) return s;
        if (ctx.Headers.TryGetValue("x-topic", out var h)) return h;
        return "*";
    }
}

/// <summary>Thrown when a publish or consume request exceeds the configured rate limit.</summary>
public sealed class RateLimitExceededException : Exception
{
    public string   ClientId   { get; }
    public string   Topic      { get; }
    public TimeSpan RetryAfter { get; }

    public RateLimitExceededException(string clientId, string topic, TimeSpan retryAfter)
        : base($"Rate limit exceeded for client '{clientId}' on topic '{topic}'. Retry after {retryAfter.TotalMilliseconds:F0}ms.")
    {
        ClientId   = clientId;
        Topic      = topic;
        RetryAfter = retryAfter;
    }
}
