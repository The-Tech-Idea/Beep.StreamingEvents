using TheTechIdea.Beep.StreamandEvents.Demo.Examples.DlqRetry;
using TheTechIdea.Beep.StreamandEvents.Demo.Examples.Functions;
using TheTechIdea.Beep.StreamandEvents.Demo.Examples.Connectors;
using TheTechIdea.Beep.StreamandEvents.Demo.Examples.OutboxPattern;
using TheTechIdea.Beep.StreamandEvents.Demo.Examples.SagaPattern;
using TheTechIdea.Beep.StreamandEvents.Demo.Examples.GeoReplication;
using TheTechIdea.Beep.StreamandEvents.Demo.Examples.SingleNode;
using TheTechIdea.Beep.StreamandEvents.Demo.Examples.SchemaRegistry;
using TheTechIdea.Beep.StreamandEvents.Demo.Examples.ThreeNodeCluster;

var demoName = (args.FirstOrDefault() ?? Environment.GetEnvironmentVariable("BEEP_demoExample") ?? "three-node-cluster")
	.Trim()
	.ToLowerInvariant();

var exitCode = demoName switch
{
	"connectors" or "connector" => await new ConnectorsDemo().RunAsync().ConfigureAwait(false),
	"dlq-retry" or "dlq" => await new DlqRetryDemo().RunAsync().ConfigureAwait(false),
	"functions" or "function" => await new FunctionsDemo().RunAsync().ConfigureAwait(false),
	"outbox-pattern" or "outbox" => await new OutboxPatternDemo().RunAsync().ConfigureAwait(false),
	"geo-replication" or "geo" => await new GeoReplicationDemo().RunAsync().ConfigureAwait(false),
	"saga-pattern" or "saga" => await new SagaPatternDemo().RunAsync().ConfigureAwait(false),
	"single-node" or "quickstart" => await new SingleNodeQuickStartDemo().RunAsync().ConfigureAwait(false),
	"schema-registry" or "schema" => await new SchemaRegistryDemo().RunAsync().ConfigureAwait(false),
	"three-node-cluster" or "cluster" => await new ThreeNodeClusterDemo().RunAsync().ConfigureAwait(false),
	_ => ReportUnknownDemo(demoName)
};

return exitCode;

static int ReportUnknownDemo(string demoName)
{
	Console.Error.WriteLine($"Unknown demo '{demoName}'. Supported values: connectors, dlq-retry, functions, geo-replication, outbox-pattern, saga-pattern, single-node, schema-registry, three-node-cluster.");
	return 1;
}


