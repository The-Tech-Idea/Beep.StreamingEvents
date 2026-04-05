// ============================================================================
// Beep Streaming — Circuit Breaker Example
// ============================================================================
// Demonstrates wrapping an IBrokerAdapter with StreamCircuitBreaker for
// resilience against broker failures. Three-state: Closed → Open → HalfOpen.
// Pair with: circuit-breaker.properties

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Examples
{
    public static class CircuitBreakerExample
    {
        /// <summary>
        /// Creates a circuit-breaker-wrapped broker, simulates failures,
        /// and demonstrates automatic state transitions.
        /// </summary>
        public static async Task RunAsync(CancellationToken ct = default)
        {
            Console.WriteLine("=== Circuit Breaker Example ===\n");

            // ── 1. Create inner broker ────────────────────────────────────────
            var innerBroker = new InMemoryBrokerAdapter();

            // ── 2. Wrap with circuit breaker ──────────────────────────────────
            var options = new CircuitBreakerOptions
            {
                FailureThreshold = 3,                      // trip after 3 failures
                OpenDuration = TimeSpan.FromSeconds(2)     // stay open for 2s
            };

            var circuitBreaker = new StreamCircuitBreaker(innerBroker, options);

            // Listen for state changes
            circuitBreaker.StateChanged += (sender, args) =>
            {
                Console.WriteLine($"  ⚡ Circuit state changed: {args.Previous} → {args.Current}");
            };

            Console.WriteLine($"  Broker type              : {circuitBreaker.BrokerType}");
            Console.WriteLine($"  Failure threshold        : {options.FailureThreshold}");
            Console.WriteLine($"  Open duration            : {options.OpenDuration}");
            Console.WriteLine($"  Initial state            : {circuitBreaker.State}\n");

            // ── 3. Connect and create topic ───────────────────────────────────
            await circuitBreaker.ConnectAsync(ct);
            await circuitBreaker.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName = "events.critical",
                PartitionCount = 1
            }, ct);

            // ── 4. Successful publish (circuit stays Closed) ──────────────────
            Console.WriteLine("  Phase 1: Successful publishes (Closed state)");
            for (int i = 0; i < 3; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(new { EventNum = i });
                var result = await circuitBreaker.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "events.critical",
                    EventId = $"ok-{i}",
                    PayloadBytes = payload,
                    ContentType = "application/json"
                }, ct);
                Console.WriteLine($"    Published ok-{i}: {result.Success} (state={circuitBreaker.State})");
            }

            // ── 5. Simulate failures → circuit trips Open ────────────────────
            Console.WriteLine("\n  Phase 2: Simulating broker failures...");

            // Manually trip the circuit (in real scenarios, consecutive
            // PublishAsync failures against a down broker would trip it)
            circuitBreaker.TripOpen();
            Console.WriteLine($"    Manually tripped circuit: state={circuitBreaker.State}");

            // Attempt to publish while circuit is Open → throws CircuitOpenException
            Console.WriteLine("\n  Phase 3: Publishing while circuit is Open...");
            try
            {
                await circuitBreaker.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "events.critical",
                    EventId = "fail-attempt",
                    PayloadBytes = Array.Empty<byte>(),
                    ContentType = "application/json"
                }, ct);
            }
            catch (CircuitOpenException ex)
            {
                Console.WriteLine($"    ❌ CircuitOpenException: {ex.Message}");
                Console.WriteLine($"       State: {circuitBreaker.State}");
            }

            // ── 6. Wait for HalfOpen, then successful publish → resets ───────
            Console.WriteLine($"\n  Phase 4: Waiting {options.OpenDuration.TotalSeconds}s for HalfOpen...");
            await Task.Delay(options.OpenDuration + TimeSpan.FromMilliseconds(200), ct);
            Console.WriteLine($"    Current state: {circuitBreaker.State}");

            // Reset the circuit manually (simulates a successful probe)
            circuitBreaker.Reset();
            Console.WriteLine($"    Reset circuit: state={circuitBreaker.State}");

            // Verify publish works again
            var recoveryResult = await circuitBreaker.PublishAsync(new BrokerPublishRequest
            {
                Topic = "events.critical",
                EventId = "recovery-1",
                PayloadBytes = JsonSerializer.SerializeToUtf8Bytes(new { Status = "recovered" }),
                ContentType = "application/json"
            }, ct);
            Console.WriteLine($"    Published after recovery: {recoveryResult.Success} (state={circuitBreaker.State})");

            // ── 7. Config-file driven setup ───────────────────────────────────
            Console.WriteLine("\n  Config-file equivalent:");
            var config = BeepStreamConfigFile.Load("circuit-breaker.properties");
            Console.WriteLine($"    failure.threshold      = {config.GetString("broker.circuit.failure.threshold")}");
            Console.WriteLine($"    open.duration          = {config.GetString("broker.circuit.open.duration")}");
            Console.WriteLine($"    half.open.max.attempts = {config.GetString("broker.circuit.half.open.max.attempts")}");
            Console.WriteLine($"    inner broker type      = {config.GetString("broker.circuit.inner.type")}");

            // ── 8. Cleanup ────────────────────────────────────────────────────
            await circuitBreaker.DisconnectAsync(ct);
            circuitBreaker.Dispose();
            innerBroker.Dispose();

            Console.WriteLine("\n=== Circuit Breaker Example Complete ===\n");
        }
    }
}