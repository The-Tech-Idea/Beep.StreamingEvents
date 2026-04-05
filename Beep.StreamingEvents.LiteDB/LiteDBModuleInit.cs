using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Auto-registers the LiteDB provider factory when this assembly is loaded.
    /// </summary>
    internal static class LiteDBModuleInit
    {
        [ModuleInitializer]
        public static void Initialize() =>
            BeepStreaming.RegisterProviderFactory("litedb", new LiteDBProviderFactory());
    }
}
