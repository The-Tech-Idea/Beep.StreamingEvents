using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Spectre.Console;
using Spectre.Console.Cli;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace TheTechIdea.Beep.StreamandEvents.Console.Commands.Function;

/// <summary>beep-stream function deploy --name ... --input ... --output ... [--type ...] [--parallelism ...] [--class ...] [--expr ...] [--dead-letter ...] [--max-retries ...]</summary>
internal sealed class FunctionDeployCommand : AsyncCommand<FunctionDeployCommand.Settings>
{
    public sealed class Settings : CommandSettings
    {
        [CommandOption("--name <name>")]
        [Description("Function name.")]
        public string Name { get; init; } = string.Empty;

        [CommandOption("--input <topic>")]
        [Description("Input topic.")]
        public string InputTopic { get; init; } = string.Empty;

        [CommandOption("--output <topic>")]
        [Description("Output topic.")]
        public string OutputTopic { get; init; } = string.Empty;

        [CommandOption("--type <type>")]
        [Description("Function type: Filter, Map, FlatMap, Aggregate, Join (default: Filter).")]
        public string Type { get; init; } = "Filter";

        [CommandOption("--parallelism <count>")]
        [Description("Parallelism level (default: 1).")]
        public int Parallelism { get; init; } = 1;

        [CommandOption("--class <className>")]
        [Description("Class name (for compiled functions).")]
        public string? ClassName { get; init; }

        [CommandOption("--expr <expression>")]
        [Description("Expression (for expression-based functions).")]
        public string? Expression { get; init; }

        [CommandOption("--dead-letter <topic>")]
        [Description("Dead-letter topic for failed messages.")]
        public string? DeadLetterTopic { get; init; }

        [CommandOption("--max-retries <count>")]
        [Description("Max retries (default: 3).")]
        public int MaxRetries { get; init; } = 3;
    }

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Name) || string.IsNullOrWhiteSpace(settings.InputTopic))
        {
            AnsiConsole.MarkupLine("[red]Error:[/] --name and --input are required.");
            return 1;
        }

        var admin = PlatformHost.Services.GetRequiredService<IStreamingAdminService>();
        var vm = new DeployFunctionViewModel
        {
            Name            = settings.Name,
            InputTopic      = settings.InputTopic,
            OutputTopic     = settings.OutputTopic,
            Type            = settings.Type,
            Parallelism     = settings.Parallelism,
            ClassName       = settings.ClassName,
            Expression      = settings.Expression,
            DeadLetterTopic = settings.DeadLetterTopic,
            MaxRetries      = settings.MaxRetries
        };

        var result = await admin.DeployFunctionAsync(vm).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(result.ErrorMessage ?? "Deploy failed")}");
            return 1;
        }

        var f = result.Value!;
        AnsiConsole.MarkupLine($"[green]✓ Function '{Markup.Escape(f.Name)}' deployed[/]  (type: {Markup.Escape(f.Type)}, parallelism: {f.Parallelism})");
        return 0;
    }
}
