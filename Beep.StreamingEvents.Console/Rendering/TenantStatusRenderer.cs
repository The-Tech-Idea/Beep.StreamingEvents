using Spectre.Console;
using System.Collections.Generic;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

/// <summary>
/// Shared rendering helpers for tenant lifecycle commands.
/// </summary>
internal static class TenantStatusRenderer
{
    // ── Badges ────────────────────────────────────────────────────────────────

    public static string StatusBadge(string status) => status switch
    {
        "Active"    => "[green]● Active[/]",
        "Suspended" => "[yellow]⏸ Suspended[/]",
        "Retired"   => "[grey]🗑 Retired[/]",
        _           => $"[grey]{status}[/]"
    };

    public static string TierBadge(string tier) => tier switch
    {
        "Free"     => "[grey]Free[/]",
        "Premium"  => "[gold1]Premium[/]",
        _          => "[blue]Standard[/]"
    };

    // ── Tables ────────────────────────────────────────────────────────────────

    /// <summary>Renders the full tenant list table.</summary>
    public static void RenderTable(IReadOnlyList<TenantRecord> records)
    {
        if (records.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No tenants registered.[/]");
            return;
        }

        AnsiConsole.MarkupLine($"[cyan]Tenants ({records.Count})[/]");
        AnsiConsole.WriteLine();

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[grey]Tenant ID[/]")
            .AddColumn("[grey]Name[/]")
            .AddColumn("[grey]Status[/]")
            .AddColumn("[grey]Tier[/]")
            .AddColumn("[grey]Registered[/]");

        foreach (var t in records)
        {
            table.AddRow(
                $"[white]{Markup.Escape(t.TenantId)}[/]",
                Markup.Escape(t.TenantName ?? "-"),
                StatusBadge(t.Status),
                TierBadge(t.Tier),
                t.RegisteredAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC"
            );
        }

        AnsiConsole.Write(table);
    }

    /// <summary>Renders tenant list from admin-service DTOs.</summary>
    public static void RenderTable(IReadOnlyList<TenantDto> dtos)
    {
        if (dtos.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No tenants registered.[/]");
            return;
        }

        AnsiConsole.MarkupLine($"[cyan]Tenants ({dtos.Count})[/]");
        AnsiConsole.WriteLine();

        var table = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[grey]Tenant ID[/]")
            .AddColumn("[grey]Name[/]")
            .AddColumn("[grey]Namespace[/]")
            .AddColumn("[grey]Status[/]")
            .AddColumn("[grey]Tier[/]")
            .AddColumn("[grey]Topics[/]")
            .AddColumn("[grey]Registered[/]");

        foreach (var t in dtos)
        {
            var status = !string.IsNullOrEmpty(t.Status)
                ? StatusBadge(t.Status)
                : (t.IsActive ? StatusBadge("Active") : StatusBadge("Suspended"));

            var tier = !string.IsNullOrEmpty(t.Tier) ? TierBadge(t.Tier) : "[grey]-[/]";

            var registered = t.RegisteredAt != default
                ? t.RegisteredAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC"
                : "[grey]-[/]";

            table.AddRow(
                $"[white]{Markup.Escape(t.TenantId)}[/]",
                Markup.Escape(t.Name),
                Markup.Escape(t.Namespace),
                status,
                tier,
                t.AssignedTopicCount.ToString(),
                registered);
        }

        AnsiConsole.Write(table);
    }

    /// <summary>Renders full tenant detail from an enriched DTO.</summary>
    public static void RenderDetail(TenantDto dto)
    {
        AnsiConsole.MarkupLine($"[cyan]Tenant: {Markup.Escape(dto.TenantId)}[/]");
        AnsiConsole.WriteLine();

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(18));
        grid.AddColumn();

        void Row(string label, string value) =>
            grid.AddRow($"[grey]{label}[/]", value);

        Row("Name",           Markup.Escape(dto.Name));
        Row("Status",         !string.IsNullOrEmpty(dto.Status)
                                  ? StatusBadge(dto.Status)
                                  : (dto.IsActive ? StatusBadge("Active") : StatusBadge("Suspended")));
        Row("Tier",           !string.IsNullOrEmpty(dto.Tier) ? TierBadge(dto.Tier) : "[grey]-[/]");
        Row("Registered",     dto.RegisteredAt != default
                                  ? dto.RegisteredAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC"
                                  : "[grey]-[/]");

        if (dto.SuspendedAt.HasValue)
            Row("Suspended At",  dto.SuspendedAt.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC");

        if (!string.IsNullOrEmpty(dto.SuspensionReason))
            Row("Susp. Reason",  Markup.Escape(dto.SuspensionReason));

        Row("Namespace",      $"[italic]{Markup.Escape(dto.Namespace)}[/]");

        AnsiConsole.Write(grid);

        if (dto.Quota is not null)
            RenderQuota(dto.Quota);
    }

    /// <summary>Renders the full tenant detail panel.</summary>
    public static void RenderDetail(TenantRecord record)
    {
        AnsiConsole.MarkupLine($"[cyan]Tenant: {Markup.Escape(record.TenantId)}[/]");
        AnsiConsole.WriteLine();

        var grid = new Grid();
        grid.AddColumn(new GridColumn().Width(18));
        grid.AddColumn();

        void Row(string label, string value) =>
            grid.AddRow($"[grey]{label}[/]", value);

        Row("Name",           Markup.Escape(record.TenantName ?? "(none)"));
        Row("Status",         StatusBadge(record.Status));
        Row("Tier",           TierBadge(record.Tier));
        Row("Registered",     record.RegisteredAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC");

        if (record.SuspendedAt.HasValue)
            Row("Suspended At",  record.SuspendedAt.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm") + " UTC");

        if (!string.IsNullOrEmpty(record.SuspensionReason))
            Row("Susp. Reason",  Markup.Escape(record.SuspensionReason));

        Row("Namespace",      $"[italic]{Markup.Escape(record.TenantId)}/[/]");

        AnsiConsole.Write(grid);
    }

    /// <summary>Renders quota policy for a tenant.</summary>
    public static void RenderQuota(TenantQuotaPolicy quota)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[cyan]Quota Policy[/]");

        var table = new Table()
            .Border(TableBorder.Simple)
            .AddColumn("[grey]Limit[/]")
            .AddColumn("[grey]Value[/]");

        string Fmt(int v) => v == 0 ? "[grey]unlimited[/]" : $"[white]{v:N0}[/]";

        table.AddRow("Publish rate / sec",   Fmt(quota.MaxPublishRatePerSecond));
        table.AddRow("Consume rate / sec",   Fmt(quota.MaxConsumeRatePerSecond));
        table.AddRow("Channel capacity",     Fmt(quota.MaxChannelCapacityPerTopic));
        table.AddRow("Max topics",           Fmt(quota.MaxTopicsAllowed));
        table.AddRow("Max consumers",        Fmt(quota.MaxConcurrentConsumers));
        table.AddRow("Max msg size",         quota.MessageSizeLimitBytes == 0
                                                 ? "[grey]unlimited[/]"
                                                 : $"[white]{quota.MessageSizeLimitBytes / 1024:N0} KB[/]");

        AnsiConsole.Write(table);
    }
}
