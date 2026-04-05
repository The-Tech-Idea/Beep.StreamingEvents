using System.Runtime.CompilerServices;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Auto-registers the SQL Server provider factory when this assembly is loaded.
    /// </summary>
    internal static class SqlServerModuleInit
    {
        [ModuleInitializer]
        public static void Initialize() =>
            BeepStreaming.RegisterProviderFactory("sqlserver", new SqlServerProviderFactory());
    }
}
