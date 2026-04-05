using Spectre.Console;
using TheTechIdea.Beep.StreamandEvents.Security;

namespace TheTechIdea.Beep.StreamandEvents.Console.Rendering;

internal static class EncryptionRenderer
{
    internal static void RenderTopicConfig(string topic, TopicEncryptionConfig config)
    {
        var panel = new Panel(
            new Rows(
                new Markup($"[bold]Topic:[/]     {Markup.Escape(topic)}"),
                new Markup($"[bold]Enabled:[/]   {(config.Enabled ? "[green]Yes[/]" : "[grey]No[/]")}"),
                new Markup($"[bold]Key ID:[/]    {Markup.Escape(config.KeyId)}"),
                new Markup($"[bold]Algorithm:[/] {Markup.Escape(config.Algorithm)}")))
        {
            Header = new PanelHeader("Topic Encryption"),
            Border = BoxBorder.Rounded
        };
        AnsiConsole.Write(panel);
    }
}
