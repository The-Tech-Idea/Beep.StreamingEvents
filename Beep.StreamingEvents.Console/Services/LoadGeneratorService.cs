using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Services;

/// <summary>
/// Rate-limited message producer used by the load-generation mode of <c>produce</c>.
/// </summary>
public sealed class LoadGeneratorService
{
    /// <summary>Progress snapshot reported during a run.</summary>
    public sealed record GenProgress(int Produced, int Total, int Errors, TimeSpan Elapsed);

    /// <summary>
    /// Appends <paramref name="count"/> messages to <paramref name="topic"/> at up to
    /// <paramref name="ratePerSec"/> messages per second.  Returns the number of errors.
    /// </summary>
    public async Task<int> RunAsync(
        IStreamStorageProvider storage,
        string topic,
        int specifiedPartition,
        int partitionCount,
        int count,
        int ratePerSec,
        string? template,
        IProgress<GenProgress> progress,
        CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int produced = 0, errors = 0;
        int delayMs  = ratePerSec > 0 ? Math.Max(1, 1000 / ratePerSec) : 0;
        int pCount   = Math.Max(1, partitionCount);

        for (int seq = 0; seq < count && !ct.IsCancellationRequested; seq++)
        {
            int p = specifiedPartition >= 0 ? specifiedPartition % pCount : seq % pCount;
            try
            {
                var payload = System.Text.Encoding.UTF8.GetBytes(
                    MessageTemplateEngine.Resolve(template, seq));

                var msg = new StoredMessage
                {
                    Key       = $"gen-{seq}",
                    Value     = payload,
                    Headers   = new Dictionary<string, string> { ["source"] = "beep-load-gen" },
                    EventType = "LoadGenEvent",
                    EventId   = Guid.NewGuid().ToString(),
                    Timestamp = DateTime.UtcNow
                };

                await storage.AppendAsync(topic, p, msg, ct);
                produced++;
            }
            catch (OperationCanceledException) { break; }
            catch { errors++; }

            progress.Report(new GenProgress(produced, count, errors, sw.Elapsed));

            if (delayMs > 0)
                await Task.Delay(delayMs, ct).ConfigureAwait(false);
        }

        return errors;
    }
}
