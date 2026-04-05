using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Quota;

/// <summary>beep-stream quota set --tenant ... [--max-topics ...] [--max-partitions ...] [--max-storage ...] [--max-msg-sec ...] [--max-cg ...] [--enforcement ...]</summary>
internal sealed class QuotaSetCommand : AsyncCommand<QuotaSetCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--tenant <id>")]
        [Description("Tenant identifier.")]
        public string TenantId { get; init; } = string.Empty;

        [CommandOption("--max-topics <count>")]
        [Description("Maximum topics allowed.")]
        public int? MaxTopics { get; init; }

        [CommandOption("--max-partitions <count>")]
        [Description("Maximum partitions per topic.")]
        public int? MaxPartitions { get; init; }

        [CommandOption("--max-storage <bytes>")]
        [Description("Maximum storage bytes.")]
        public long? MaxStorage { get; init; }

        [CommandOption("--max-msg-sec <count>")]
        [Description("Maximum messages per second.")]
        public int? MaxMsgSec { get; init; }

        [CommandOption("--max-cg <count>")]
        [Description("Maximum consumer groups.")]
        public int? MaxCG { get; init; }

        [CommandOption("--enforcement <mode>")]
        [Description("Enforcement mode: Hard, Soft (default: Hard).")]
        public string Enforcement { get; init; } = "Hard";
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.TenantId))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --tenant is required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new SetTenantQuotaViewModel
        {
            TenantId              = settings.TenantId,
            MaxTopics             = settings.MaxTopics,
            MaxPartitionsPerTopic = settings.MaxPartitions,
            MaxStorageBytes       = settings.MaxStorage,
            MaxMessagesPerSecond  = settings.MaxMsgSec,
            MaxConsumerGroups     = settings.MaxCG,
            Enforcement           = settings.Enforcement
        };

        var result = await admin.SetTenantQuotaAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Set failed")}");
            return 1;
        }

        AnsiConsole.MarkupLine($"[green]✓ Quota set for tenant '{Markup.Escape(settings.TenantId)}'[/]  (enforcement: {Markup.Escape(settings.Enforcement)})");
        return 0;
    }
}
