using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Storage;

[Description("Verify storage backend connectivity and perform a round-trip health check")]
internal sealed class StorageVerifyCommand : AsyncCommand<StorageVerifyCommand.Settings>
{
    public sealed class Settings : CommandSettings { }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken ct)
    {
        var storage = PlatformHost.Services.GetRequiredService<IStreamStorageProvider>();
        int failed = 0;

        AnsiConsole.MarkupLine("[bold]Storage verification[/]");
        AnsiConsole.WriteLine();

        // Step 1: List topics
        failed += await RunStep("List topics", async () =>
        {
            var sw = Stopwatch.StartNew();
            var topics = await storage.ListTopicsAsync(ct).ConfigureAwait(false);
            sw.Stop();
            return $"{topics.Count} topics ({sw.ElapsedMilliseconds} ms)";
        }).ConfigureAwait(false);

        // Step 2: Round-trip write / read / delete
        const string TestTopic = "__beep_verify_tmp__";

        failed += await RunStep("Create test topic", async () =>
        {
            if (!await storage.TopicExistsAsync(TestTopic, ct).ConfigureAwait(false))
                await storage.CreateTopicAsync(TestTopic, 1, new TopicStorageConfig(), ct).ConfigureAwait(false);
            return "created";
        }).ConfigureAwait(false);

        failed += await RunStep("Append test message", async () =>
        {
            var msg = new StoredMessage
            {
                Key       = "verify-key",
                Value     = System.Text.Encoding.UTF8.GetBytes("beep-verify"),
                Timestamp = DateTime.UtcNow,
                EventType = "verify",
                EventId   = Guid.NewGuid().ToString()
            };
            var offset = await storage.AppendAsync(TestTopic, 0, msg, ct).ConfigureAwait(false);
            return $"offset = {offset}";
        }).ConfigureAwait(false);

        failed += await RunStep("Read test message", async () =>
        {
            var msgs = await storage.ReadAsync(TestTopic, 0, 0, 10, ct).ConfigureAwait(false);
            return msgs.Count > 0
                ? $"read {msgs.Count} message(s)"
                : throw new Exception("No messages returned");
        }).ConfigureAwait(false);

        failed += await RunStep("Delete test topic", async () =>
        {
            await storage.DeleteTopicAsync(TestTopic, ct).ConfigureAwait(false);
            return "deleted";
        }).ConfigureAwait(false);

        AnsiConsole.WriteLine();
        if (failed == 0)
            AnsiConsole.MarkupLine("[green]✓ All checks passed[/]");
        else
            AnsiConsole.MarkupLine($"[red]✗ {failed} check(s) failed[/]");

        return failed == 0 ? 0 : 1;
    }

    private static async Task<int> RunStep(string name, Func<Task<string>> action)
    {
        AnsiConsole.Markup($"  [dim]●[/] {name,-35} ");
        try
        {
            var detail = await action().ConfigureAwait(false);
            AnsiConsole.MarkupLine($"[green]✓[/] [dim]{Markup.Escape(detail)}[/]");
            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]✗ {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }
}
