namespace TheTechIdea.Beep.StreamandEvents.Demo.Shared;

internal static class DemoConsole
{
    public static void WriteBanner(DemoNodeOptions options, string title)
    {
        Console.WriteLine("╔════════════════════════════════════════════╗");
        Console.WriteLine($"║{title,42}║");
        Console.WriteLine("╠════════════════════════════════════════════╣");
        Console.WriteLine($"║  Node   : {options.NodeId,-35}║");
        Console.WriteLine($"║  Role   : {(options.IsLeader ? "★ ControllerBroker (Leader)" : $"  {options.Role} (Follower)"),-35}║");
        Console.WriteLine($"║  Config : {options.ConfigFile,-35}║");
        Console.WriteLine($"║  Storage: {options.StorageProvider,-35}║");
        Console.WriteLine($"║  Admin  : {options.InfoUrl,-35}║");
        Console.WriteLine($"║  Health : {options.HealthUrl,-35}║");
        Console.WriteLine("╚════════════════════════════════════════════╝");
    }

    public static void WriteStartupStatus(string nodeId, DateTime startedAtUtc, bool endpointsAvailable, string adminBaseUrl, int metricsPort)
    {
        Console.WriteLine($"[{nodeId}] Node started — {startedAtUtc:HH:mm:ss} UTC");

        if (endpointsAvailable)
        {
            Console.WriteLine($"[{nodeId}] Admin endpoint ready → {adminBaseUrl}/info");
            Console.WriteLine($"[{nodeId}] Health endpoint ready → {adminBaseUrl}/health");
            return;
        }

        Console.WriteLine($"[{nodeId}] WARNING: Admin/health endpoints NOT available (port {metricsPort} in use). Node is fully operational.");
    }

    public static void WriteIdleNotice(string nodeId)
        => Console.WriteLine($"[{nodeId}] No topics assigned at startup. Node stays healthy and idle until topics are created through admin or external clients.");

    public static void WriteShutdownStarting(string nodeId)
        => Console.WriteLine($"[{nodeId}] Shutting down…");

    public static void WriteShutdownComplete(string nodeId)
        => Console.WriteLine($"[{nodeId}] Stopped.");
}