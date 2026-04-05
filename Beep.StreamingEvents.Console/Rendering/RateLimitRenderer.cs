using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class RateLimitRenderer
{
    internal static void RenderDetail(RateLimitConfigDto cfg)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Client:[/]     {Markup.Escape(cfg.ClientId)}"),
                new Markup($"[bold]Topic:[/]      {Markup.Escape(cfg.Topic)}"),
                new Markup($"[bold]Msg/sec:[/]    {cfg.MaxMessagesPerSecond?.ToString("N0") ?? "—"}"),
                new Markup($"[bold]Bytes/sec:[/]  {cfg.MaxBytesPerSecond?.ToString("N0") ?? "—"}"),
                new Markup($"[bold]Burst:[/]      {cfg.BurstMultiplier:F1}x"),
                new Markup($"[bold]Window:[/]     {cfg.WindowSizeSeconds}s")))
        {
            Header = new PanelHeader("Rate Limit"),
            Border = BoxBorder.Rounded
        };
        AnsiConsole.Write(panel);
    }
}
