using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Demo.Shared;

internal abstract class DemoNodeBase
{
    protected virtual string DefaultConfigFile => "beep-node.json";
    protected virtual string BannerTitle => "   Beep Streaming — 3-Node Cluster Demo     ";
    protected virtual bool ShowIdleNotice => true;

    public Task<int> RunAsync() => RunNodeAsync();

    protected abstract Task<int> ExecuteAsync(DemoNodeContext context, CancellationToken cancellationToken);

    private async Task<int> RunNodeAsync()
    {
        var options = DemoConfig.Load(DefaultConfigFile);
        DemoConsole.WriteBanner(options, BannerTitle);

        var cts = RegisterCancellationHandlers(out var cancelKeyPressHandler, out var processExitHandler);
        using (cts)
        {
            var streamConfig = BeepStreamHostConfiguration.Create(key => options.Configuration[key]);
            var runtime = BeepStreamRuntimeFactory.Create(streamConfig, options.NodeId);

            using var nodeRegistry = new FileBackedNodeRegistry();
            await using var nodeInfoServer = new NodeInfoServer(runtime.Node, nodeRegistry);

            await runtime.Node.StartAsync(cts.Token).ConfigureAwait(false);
            await nodeInfoServer.StartAsync(options.MetricsPort, options.AdminHost, cts.Token).ConfigureAwait(false);

            DemoConsole.WriteStartupStatus(
                options.NodeId,
                DateTime.UtcNow,
                endpointsAvailable: nodeInfoServer.IsListening,
                options.AdminBaseUrl,
                options.MetricsPort);
            if (ShowIdleNotice)
            {
                DemoConsole.WriteIdleNotice(options.NodeId);
            }

            var context = new DemoNodeContext(options, runtime, nodeInfoServer);

            try
            {
                return await ExecuteAsync(context, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[{options.NodeId}] Fatal background task error: {ex}");
                return 1;
            }
            finally
            {
                Console.CancelKeyPress -= cancelKeyPressHandler;
                AppDomain.CurrentDomain.ProcessExit -= processExitHandler;
                DemoConsole.WriteShutdownStarting(options.NodeId);
                await nodeInfoServer.StopAsync().ConfigureAwait(false);
                await runtime.Node.StopAsync().ConfigureAwait(false);
                DemoConsole.WriteShutdownComplete(options.NodeId);
            }
        }
    }

    private static CancellationTokenSource RegisterCancellationHandlers(
        out ConsoleCancelEventHandler cancelKeyPressHandler,
        out EventHandler processExitHandler)
    {
        var cts = new CancellationTokenSource();

        cancelKeyPressHandler = (_, e) =>
        {
            e.Cancel = true;
            TryCancel(cts);
        };
        Console.CancelKeyPress += cancelKeyPressHandler;

        processExitHandler = (_, _) =>
        {
            TryCancel(cts);
            Thread.Sleep(300);
        };
        AppDomain.CurrentDomain.ProcessExit += processExitHandler;

        return cts;
    }

    private static void TryCancel(CancellationTokenSource cts)
    {
        try
        {
            if (!cts.IsCancellationRequested)
            {
                cts.Cancel();
            }
        }
        catch (ObjectDisposedException)
        {
        }
    }
}

internal sealed class DemoNodeContext
{
    public DemoNodeContext(
        DemoNodeOptions options,
        BeepStreamRuntime runtime,
        NodeInfoServer nodeInfoServer)
    {
        Options = options ?? throw new ArgumentNullException(nameof(options));
        Runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        NodeInfoServer = nodeInfoServer ?? throw new ArgumentNullException(nameof(nodeInfoServer));
    }

    public DemoNodeOptions Options { get; }
    public BeepStreamRuntime Runtime { get; }
    public BeepStreamingNode Node => Runtime.Node;
    public EventStreamingCoordinator Coordinator => Runtime.Coordinator;
    public NodeInfoServer NodeInfoServer { get; }
}