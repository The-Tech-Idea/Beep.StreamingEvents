using TheTechIdea.Beep.StreamandEvents.Console;

// Force all provider assemblies to load so their [ModuleInitializer] factories register.
// The storage assemblies self-register via ModuleInitializer — touching a type from each
// assembly is enough to trigger the initializer before any node is created.
_ = typeof(TheTechIdea.Beep.StreamandEvents.SqliteProviderFactory);
_ = typeof(TheTechIdea.Beep.StreamandEvents.LiteDBProviderFactory);
_ = typeof(TheTechIdea.Beep.StreamandEvents.SqlServerProviderFactory);
_ = typeof(TheTechIdea.Beep.StreamandEvents.PostgreSqlProviderFactory);
_ = typeof(TheTechIdea.Beep.StreamandEvents.RedisProviderFactory);

var mode = args.Length == 0 ? "repl"
         : args[0].Equals("daemon", StringComparison.OrdinalIgnoreCase) ? "daemon"
         : "command";

return mode switch
{
    "repl"   => await BeepRepl.RunAsync(args).ConfigureAwait(false),
    "daemon" => await DaemonHost.RunAsync(args).ConfigureAwait(false),
    _        => await CommandDispatch.RunAsync(args).ConfigureAwait(false)
};

