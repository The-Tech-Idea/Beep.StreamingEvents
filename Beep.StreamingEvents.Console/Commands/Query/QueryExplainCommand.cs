using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Console.Rendering;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Query;

/// <summary>beep-stream query explain &lt;ql&gt;</summary>
internal sealed class QueryExplainCommand : AsyncCommand<QueryExplainCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<ql>")]
        [Description("BeepQL query string.")]
        public string Ql { get; init; } = string.Empty;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var result = await admin.ExplainQueryAsync(settings.Ql).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Explain failed")}");
            return 1;
        }

        QueryResultRenderer.RenderPlan(result.Value!);
        return 0;
    }
}
