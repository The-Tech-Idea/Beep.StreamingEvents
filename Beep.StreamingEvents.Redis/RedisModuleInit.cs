using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Auto-registers the Redis provider factory when this assembly is loaded.
    /// </summary>
    internal static class RedisModuleInit
    {
        [ModuleInitializer]
        public static void Initialize() =>
            BeepStreaming.RegisterProviderFactory("redis", new RedisProviderFactory());
    }
}
