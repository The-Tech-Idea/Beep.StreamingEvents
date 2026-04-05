var builder = DistributedApplication.CreateBuilder(args);

// Configurable path to the streaming node properties file.
// Set Parameters:streaming-config-path in appsettings.Development.json for local dev.
var streamingConfigPath = builder.AddParameter("streaming-config-path", secret: false);

// Optional: Redis for distributed caching (uncomment to enable)
// var cache = builder.AddRedis("cache")
//     .WithRedisInsight();

// Optional: Postgres for persistent audit log storage (uncomment to enable)
// var postgres = builder.AddPostgres("postgres")
//     .WithPgAdmin()
//     .AddDatabase("beepaudit");

var apiService = builder.AddProject<Projects.Beep_StreamingEvents_Web_ApiService>("apiservice")
    .WithHttpHealthCheck("/health")
    .WithEnvironment("Streaming__ConfigPath", streamingConfigPath);
// Uncomment when Redis / Postgres are enabled above:
// .WithReference(cache).WaitFor(cache)
// .WithReference(postgres).WaitFor(postgres)

builder.AddProject<Projects.Beep_StreamingEvents_Web_Web>("webfrontend")
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(apiService)
    .WaitFor(apiService);

// ── 3-Node cluster demo ───────────────────────────────────────────────────────
// Each node runs the same console binary driven by its own beep-node.json config.
// BEEP_configFile points each process to its node-specific JSON file (copied to
// the output directory by the Demo.Node csproj).
//
// BEEP_storage__file__dataDir overrides the data directory with a shared absolute
// path so that all three nodes write to — and poll from — the same file store,
// enabling true cross-process publish/subscribe (StorageBackedBrokerAdapter polls
// storage every 500 ms when no in-memory notification arrives).
//
// To switch provider: change storageProvider in the config files and update
// the connection string env var (e.g. BEEP_storage__sqlite__connectionString).

var sharedDataDir = Path.Combine(Path.GetTempPath(), "beep-cluster-demo");

// ── Pre-flight: kill zombie processes from a previous failed run ──────────────
// If AppHost crashed without cleaning up, old demo nodes may still hold the
// NodeInfoServer admin ports, causing every new run to fail.  Release them now.
// NOTE: Do NOT use WithHttpEndpoint on demo nodes — they are console apps that
//       own their own HttpListener ports via NodeInfoServer.  If Aspire DCP
//       registered those ports as proxied endpoints it would bind them before
//       the node process starts, permanently blocking NodeInfoServer.
static void KillPortOwner(int port)
{
    try
    {
        // Parse "netstat -ano" output directly in .NET — no shell escaping issues.
        var psi = new System.Diagnostics.ProcessStartInfo("netstat", "-ano")
        {
            UseShellExecute        = false,
            CreateNoWindow         = true,
            RedirectStandardOutput = true,
        };
        using var netstat = System.Diagnostics.Process.Start(psi);
        if (netstat is null) return;
        var output = netstat.StandardOutput.ReadToEnd();
        netstat.WaitForExit(3000);

        foreach (var line in output.Split('\n'))
        {
            if (!line.Contains($":{port}") || !line.Contains("LISTENING")) continue;
            var parts = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5 || !int.TryParse(parts[^1], out var pid) || pid <= 4) continue;
            try
            {
                System.Diagnostics.Process.GetProcessById(pid).Kill(entireProcessTree: true);
                Console.WriteLine($"[AppHost] Killed PID {pid} (was holding port {port})");
            }
            catch { /* already gone */ }
        }
    }
    catch { /* best-effort */ }
}
foreach (var demoPort in new[] { 9091, 9092, 9093 })
    KillPortOwner(demoPort);
// Give the OS a moment to fully release port bindings.
System.Threading.Thread.Sleep(600);

// Clean up stale segment files from previous runs so nodes don't inherit
// orphaned file locks or corrupted offsets from zombie processes.
if (Directory.Exists(sharedDataDir))
{
    try   { Directory.Delete(sharedDataDir, recursive: true); }
    catch { /* best-effort: a live process may still hold handles */ }
}
Directory.CreateDirectory(sharedDataDir);

var demoLeader = builder.AddProject<Projects.Beep_StreamingEvents_Demo_Node>("demo-node-leader")
    .WithEnvironment("BEEP_configFile",                "config/beep-node-leader.json")
    .WithEnvironment("BEEP_nodeId",                    "node-leader")
    .WithEnvironment("BEEP_role",                      "ControllerBroker")
    .WithEnvironment("BEEP_adminHost",                 "localhost")
    .WithEnvironment("BEEP_metricsPort",               "9091")
    .WithEnvironment("BEEP_storage__file__dataDir",    sharedDataDir);
    // Note: no WithHttpEndpoint/WithHttpHealthCheck — NodeInfoServer in the console app
    // owns port 9091 directly via HttpListener. Aspire registering the same port as a
    // proxied endpoint would bind it before the process starts, blocking NodeInfoServer.

builder.AddProject<Projects.Beep_StreamingEvents_Demo_Node>("demo-node-follower-1")
    .WithEnvironment("BEEP_configFile",                "config/beep-node-follower-1.json")
    .WithEnvironment("BEEP_nodeId",                    "node-follower-1")
    .WithEnvironment("BEEP_role",                      "Broker")
    .WithEnvironment("BEEP_adminHost",                 "localhost")
    .WithEnvironment("BEEP_metricsPort",               "9092")
    .WithEnvironment("BEEP_leaderNodeId",              "node-leader")
    .WithEnvironment("BEEP_storage__file__dataDir",    sharedDataDir)
    .WaitFor(demoLeader);

builder.AddProject<Projects.Beep_StreamingEvents_Demo_Node>("demo-node-follower-2")
    .WithEnvironment("BEEP_configFile",                "config/beep-node-follower-2.json")
    .WithEnvironment("BEEP_nodeId",                    "node-follower-2")
    .WithEnvironment("BEEP_role",                      "Observer")
    .WithEnvironment("BEEP_adminHost",                 "localhost")
    .WithEnvironment("BEEP_metricsPort",               "9093")
    .WithEnvironment("BEEP_leaderNodeId",              "node-leader")
    .WithEnvironment("BEEP_storage__file__dataDir",    sharedDataDir)
    .WaitFor(demoLeader);

builder.Build().Run();
