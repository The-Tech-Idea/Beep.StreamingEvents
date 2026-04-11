using Spectre.Console.Cli;

namespace TheTechIdea.Beep.StreamandEvents.Console;

// Compatibility wrapper for the Spectre 0.55 cancellation-token command surface.
public abstract class AsyncCommand : Command<EmptyCommandSettings>
{
    protected sealed override int Execute(
        CommandContext context,
        EmptyCommandSettings settings,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync(context, cancellationToken).GetAwaiter().GetResult();
    }

    public virtual Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
    {
        return ExecuteAsync(context);
    }

    public virtual Task<int> ExecuteAsync(CommandContext context)
    {
        throw new NotImplementedException(
            $"Override {nameof(ExecuteAsync)}({nameof(CommandContext)}) or {nameof(ExecuteAsync)}({nameof(CommandContext)}, {nameof(CancellationToken)})."
        );
    }
}

public abstract class AsyncCommand<TSettings> : Command<TSettings>
    where TSettings : CommandSettings
{
    protected sealed override int Execute(
        CommandContext context,
        TSettings settings,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync(context, settings, cancellationToken).GetAwaiter().GetResult();
    }

    public virtual Task<int> ExecuteAsync(
        CommandContext context,
        TSettings settings,
        CancellationToken cancellationToken)
    {
        return ExecuteAsync(context, settings);
    }

    public virtual Task<int> ExecuteAsync(CommandContext context, TSettings settings)
    {
        throw new NotImplementedException(
            $"Override {nameof(ExecuteAsync)}({nameof(CommandContext)}, {typeof(TSettings).Name}) or {nameof(ExecuteAsync)}({nameof(CommandContext)}, {typeof(TSettings).Name}, {nameof(CancellationToken)})."
        );
    }
}