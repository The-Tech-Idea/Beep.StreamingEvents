using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Tenant;

/// <summary>
/// beep-stream tenant register &lt;tenantId&gt; [--name ...]
/// Onboards a new tenant.
/// </summary>
internal sealed class TenantRegisterCommand : AsyncCommand<TenantRegisterCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandArgument(0, "<tenantId>")]
        [Description("Unique tenant identifier.")]
        public string TenantId { get; init; } = string.Empty;

        [CommandOption("--name <displayName>")]
        [Description("Display name for the tenant.")]
        public string? Name { get; init; }

        [CommandOption("--namespace <ns>")]
        [Description("Topic namespace prefix. Defaults to tenantId.")]
        public string? Namespace { get; init; }

        [CommandOption("--max-topics <n>")]
        [Description("Maximum number of topics allowed.")]
        public int? MaxTopics { get; init; }
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        Settings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.TenantId))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] <tenantId> is required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();

        var vm = new TenantCreateViewModel
        {
            TenantId         = settings.TenantId,
            Name             = settings.Name ?? settings.TenantId,
            Namespace        = settings.Namespace ?? settings.TenantId,
            MaxTopicsAllowed = settings.MaxTopics
        };

        var result = await admin.CreateTenantAsync(vm, cancellationToken).ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Registration failed")}");
            return 1;
        }

        var t = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ Tenant [[{Markup.Escape(t.TenantId)}]] registered[/]");
        AnsiConsole.WriteLine();

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(12));
        grid.AddColumn();
        grid.AddRow("[grey]Name[/]",      Markup.Escape(t.Name));
        grid.AddRow("[grey]Namespace[/]", Markup.Escape(t.Namespace));
        grid.AddRow("[grey]Topics[/]",    t.AssignedTopicCount.ToString());

        AnsiConsole.Write(grid);
        return 0;
    }
}
