using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Tenant;

/// <summary>
/// beep-stream tenant events &lt;tenantId&gt; [--tail]
/// Shows lifecycle events for a tenant; --tail keeps watching until Ctrl-C.
/// </summary>
internal sealed class TenantEventsCommand : AsyncCommand<TenantEventsCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<tenantId>")]
        public string TenantId { get; init; } = string.Empty;

        [CommandOption("--tail")]
        public bool Tail { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        // Verify tenant exists
        var detail = await admin.GetTenantDetailAsync(settings.TenantId, cancellationToken);
        if (!detail.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(detail.ErrorMessage ?? "Tenant not found.")}[/]");
            return 1;
        }

        AnsiConsole.MarkupLine($"[cyan]Lifecycle Events: {Markup.Escape(settings.TenantId)}[/]");
        if (settings.Tail)
            AnsiConsole.MarkupLine("[grey](tailing — press Ctrl-C to stop)[/]");
        AnsiConsole.WriteLine();

        var rule = new string('─', 80);
        AnsiConsole.MarkupLine($"[grey]{rule}[/]");

        try
        {
            await foreach (var evt in admin.StreamTenantEventsAsync(cancellationToken)
                               .ConfigureAwait(false))
            {
                // Filter to this tenant only
                if (!evt.TenantId.Equals(settings.TenantId, StringComparison.OrdinalIgnoreCase))
                    continue;

                var ts     = evt.OccurredAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC";
                var etype  = EventBadge(evt.EventType);
                var evtDetail = evt.Detail != null ? $"  {Markup.Escape(evt.Detail)}" : string.Empty;

                AnsiConsole.MarkupLine($"  [grey]{ts}[/]  {etype}{evtDetail}");

                if (!settings.Tail)
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // Ctrl-C — normal exit
        }

        AnsiConsole.MarkupLine($"[grey]{rule}[/]");
        return 0;
    }

    private static string EventBadge(string eventType) => eventType switch
    {
        TenantStreamEvent.Types.Registered => "[green]Registered[/]        ",
        TenantStreamEvent.Types.Suspended  => "[yellow]Suspended[/]         ",
        TenantStreamEvent.Types.Activated  => "[blue]Activated[/]          ",
        TenantStreamEvent.Types.Retired    => "[grey]Retired[/]            ",
        _                                  => $"[white]{Markup.Escape(eventType)}[/]"
    };
}
