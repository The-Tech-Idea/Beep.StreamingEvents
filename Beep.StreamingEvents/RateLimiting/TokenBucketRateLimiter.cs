using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.RateLimiting;

/// <summary>
/// Thread-safe token-bucket rate limiter.
/// Each (clientId, topic) pair gets its own bucket that refills at the configured rate.
/// A wildcard topic "*" applies to all topics unless a specific override exists.
/// </summary>
/// <remarks>
/// <para><b>R3-P5-01 P-29 — local-process only:</b> This limiter is not distributed.
/// For multi-instance deployments, each instance enforces limits independently.
/// Distributed enforcement requires an external coordination layer
/// (not currently implemented; tracked as R3-P5-01 G-5).</para>
/// </remarks>
public sealed class TokenBucketRateLimiter : IStreamRateLimiter
{
    private static readonly Meter _meter = new("BeepStreaming", "1.0");
    private static readonly Counter<long> _throttledCounter =
        _meter.CreateCounter<long>("streaming.rate_limit.throttled",
            description: "Number of requests denied by the rate limiter");

    private readonly ConcurrentDictionary<string, RateLimitConfig> _configs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Bucket>          _buckets = new(StringComparer.OrdinalIgnoreCase);

    // ── IStreamRateLimiter ────────────────────────────────────────────────

    public Task<RateLimitResult> TryAcquireAsync(
        string clientId, string topic, int messageCount, long byteCount, CancellationToken ct = default)
    {
        var config = ResolveConfig(clientId, topic);
        if (config is null)
            return Task.FromResult(RateLimitResult.Allow(long.MaxValue));

        var key    = BucketKey(clientId, topic);
        var bucket = _buckets.GetOrAdd(key, _ => new Bucket(config));

        // Ensure bucket uses latest config
        bucket.UpdateConfig(config);

        var result = bucket.TryConsume(messageCount, byteCount);
        if (!result.Allowed)
            _throttledCounter.Add(1,
                new KeyValuePair<string, object?>("client_id", clientId),
                new KeyValuePair<string, object?>("topic", topic));
        return Task.FromResult(result);
    }

    public void SetConfig(string clientId, string topic, RateLimitConfig config)
    {
        _configs[ConfigKey(clientId, topic)] = config ?? throw new ArgumentNullException(nameof(config));
    }

    public void RemoveConfig(string clientId, string topic)
    {
        var key = ConfigKey(clientId, topic);
        _configs.TryRemove(key, out _);
        _buckets.TryRemove(BucketKey(clientId, topic), out _);
    }

    public RateLimitConfig GetConfig(string clientId, string topic) =>
        _configs.TryGetValue(ConfigKey(clientId, topic), out var c) ? c : null;

    // ── Helpers ───────────────────────────────────────────────────────────

    private RateLimitConfig ResolveConfig(string clientId, string topic)
    {
        // Exact match first, then wildcard topic, then wildcard client
        if (_configs.TryGetValue(ConfigKey(clientId, topic), out var c)) return c;
        if (_configs.TryGetValue(ConfigKey(clientId, "*"), out c))       return c;
        if (_configs.TryGetValue(ConfigKey("*", topic), out c))          return c;
        if (_configs.TryGetValue(ConfigKey("*", "*"), out c))            return c;
        return null;
    }

    private static string ConfigKey(string clientId, string topic) => $"{clientId}|{topic}";
    private static string BucketKey(string clientId, string topic) => $"{clientId}|{topic}";

    // ── Token Bucket ──────────────────────────────────────────────────────

    private sealed class Bucket
    {
        private readonly object _lock = new();
        private double _messageTokens;
        private double _byteTokens;
        private long   _lastRefillTicks;
        private double _maxMessageTokens;
        private double _maxByteTokens;
        private double _messageRefillRate; // tokens per tick
        private double _byteRefillRate;

        public Bucket(RateLimitConfig config)
        {
            _lastRefillTicks = Environment.TickCount64;
            _messageTokens = -1;
            _byteTokens = -1;
            ApplyConfig(config);
        }

        public void UpdateConfig(RateLimitConfig config)
        {
            lock (_lock) { ApplyConfig(config); }
        }

        private void ApplyConfig(RateLimitConfig config)
        {
            double burst = Math.Max(config.BurstMultiplier, 1.0);
            int window   = Math.Max(config.WindowSizeSeconds, 1);

            if (config.MaxMessagesPerSecond.HasValue)
            {
                double rate     = config.MaxMessagesPerSecond.Value;
                _maxMessageTokens  = rate * burst * window;
                _messageRefillRate = rate / 1000.0; // per ms → per tick
                _messageTokens     = _messageTokens < 0
                    ? _maxMessageTokens
                    : Math.Min(_messageTokens, _maxMessageTokens);
            }
            else
            {
                _maxMessageTokens  = double.MaxValue;
                _messageTokens     = double.MaxValue;
                _messageRefillRate = 0;
            }

            if (config.MaxBytesPerSecond.HasValue)
            {
                double rate   = config.MaxBytesPerSecond.Value;
                _maxByteTokens  = rate * burst * window;
                _byteRefillRate = rate / 1000.0;
                _byteTokens     = _byteTokens < 0
                    ? _maxByteTokens
                    : Math.Min(_byteTokens, _maxByteTokens);
            }
            else
            {
                _maxByteTokens  = double.MaxValue;
                _byteTokens     = double.MaxValue;
                _byteRefillRate = 0;
            }
        }

        public RateLimitResult TryConsume(int messages, long bytes)
        {
            lock (_lock)
            {
                Refill();

                bool msgOk  = _messageTokens >= messages;
                bool byteOk = _byteTokens >= bytes;

                if (msgOk && byteOk)
                {
                    _messageTokens -= messages;
                    _byteTokens    -= bytes;
                    return RateLimitResult.Allow((long)Math.Min(_messageTokens, _byteTokens));
                }

                // Calculate retry-after: how long until enough tokens are available
                double msgWaitMs  = !msgOk && _messageRefillRate > 0
                    ? (messages - _messageTokens) / _messageRefillRate
                    : 0;
                double byteWaitMs = !byteOk && _byteRefillRate > 0
                    ? (bytes - _byteTokens) / _byteRefillRate
                    : 0;

                double waitMs = Math.Max(msgWaitMs, byteWaitMs);
                if (waitMs <= 0) waitMs = 1000; // fallback 1s

                return RateLimitResult.Deny(TimeSpan.FromMilliseconds(waitMs));
            }
        }

        private void Refill()
        {
            long now     = Environment.TickCount64;
            long elapsed = now - _lastRefillTicks;
            if (elapsed <= 0) return;

            _lastRefillTicks = now;

            if (_messageRefillRate > 0)
                _messageTokens = Math.Min(_maxMessageTokens, _messageTokens + elapsed * _messageRefillRate);

            if (_byteRefillRate > 0)
                _byteTokens = Math.Min(_maxByteTokens, _byteTokens + elapsed * _byteRefillRate);
        }
    }
}
