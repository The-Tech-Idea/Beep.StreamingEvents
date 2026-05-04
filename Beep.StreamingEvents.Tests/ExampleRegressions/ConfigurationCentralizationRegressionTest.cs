using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class ConfigurationCentralizationRegressionTest
{
    [Fact]
    public async Task SaveJsonAndLoadJson_RoundTripsFriendlyAndCanonicalProperties()
    {
        var root = CreateTempDirectory();
        try
        {
            var path = Path.Combine(root, "beep-node.json");
            var config = new BeepStreamConfigFile();
            config.SetNormalized("nodeId", "node-a");
            config.SetNormalized("displayName", "Node A");
            config.SetNormalized("role", "Broker");
            config.Set("storage.provider", "file");
            config.Set("storage.file.data.dir", "./data");
            config.Set("storage.file.segment.max.bytes", "2048");
            config.Set("storage.file.index.interval", "128");
            config.Set("cluster.enabled", true);
            config.Set("cluster.seeds", "http://localhost:9090,http://localhost:9091");
            config.Set("cluster.replication.factor", 2);
            config.Set("http.enabled", true);
            config.Set("http.port", 9090);
            config.Set("checkpoint.provider", "sqlite");
            config.Set("checkpoint.sqlite.connection.string", "Data Source=./checkpoint.db");

            await config.SaveJsonAsync(path);
            var json = await File.ReadAllTextAsync(path);
            var loaded = await BeepStreamConfigFile.LoadJsonAsync(path);

            Assert.Contains("\"configVersion\": 1", json, StringComparison.Ordinal);
            Assert.Contains("\"provider\": \"file\"", json, StringComparison.Ordinal);
            Assert.Contains("\"dataDirectory\": \"./data\"", json, StringComparison.Ordinal);
            Assert.Contains("\"segmentSizeBytes\": 2048", json, StringComparison.Ordinal);
            Assert.Contains("\"indexIntervalBytes\": 128", json, StringComparison.Ordinal);
            Assert.Equal("node-a", loaded.GetString("node.id"));
            Assert.Equal("Node A", loaded.GetString("node.display.name"));
            Assert.Equal("Broker", loaded.GetString("node.role"));
            Assert.Equal("file", loaded.GetString("storage.provider"));
            Assert.Equal("./data", loaded.GetString("storage.file.data.dir"));
            Assert.Equal(2048, loaded.GetLong("storage.file.segment.max.bytes"));
            Assert.Equal(128, loaded.GetInt("storage.file.index.interval"));
            Assert.Equal("http://localhost:9090,http://localhost:9091", loaded.GetString("cluster.seeds"));
            Assert.True(loaded.GetBool("http.enabled"));
            Assert.Equal(9090, loaded.GetInt("http.port"));
            Assert.Equal("sqlite", loaded.GetString("checkpoint.provider"));
            Assert.Equal("Data Source=./checkpoint.db", loaded.GetString("checkpoint.sqlite.connection.string"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ParseJsonWithDiagnostics_MissingConfigVersion_WarnsToResave()
    {
        var report = BeepStreamConfigFile.ParseJsonWithDiagnostics(
            """
            {
              "nodeId": "node-without-version",
              "storageProvider": "memory"
            }
            """);

        Assert.Equal("node-without-version", report.Config.GetString("node.id"));
        Assert.Contains(report.Warnings, warning =>
            warning.Contains("configVersion", StringComparison.OrdinalIgnoreCase)
            && warning.Contains("pre-versioned", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ParseJsonWithDiagnostics_FutureConfigVersion_WarnsAboutCompatibility()
    {
        var report = BeepStreamConfigFile.ParseJsonWithDiagnostics(
            """
            {
              "configVersion": 99,
              "nodeId": "future-node",
              "storageProvider": "memory"
            }
            """);

        Assert.Equal("future-node", report.Config.GetString("node.id"));
        Assert.Contains(report.Warnings, warning =>
            warning.Contains("configVersion 99", StringComparison.OrdinalIgnoreCase)
            && warning.Contains("newer", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task LoadJsonWithDiagnosticsAsync_LegacyFileConnectionString_WarnsAndMapsToDataDirectory()
    {
        var root = CreateTempDirectory();
        try
        {
            var path = Path.Combine(root, "beep-node.json");
            await File.WriteAllTextAsync(
                path,
                """
                {
                  "nodeId": "legacy-file-node",
                  "storageProvider": "file",
                  "storage": {
                    "file": {
                      "connectionString": "./legacy-data"
                    }
                  }
                }
                """);

            var report = await BeepStreamConfigFile.LoadJsonWithDiagnosticsAsync(path);

            Assert.Equal("file", report.Config.GetString("storage.provider"));
            Assert.Equal("./legacy-data", report.Config.GetString("storage.file.data.dir"));
            Assert.Contains(report.Warnings, warning =>
                warning.Contains("storage.file.connectionString", StringComparison.OrdinalIgnoreCase)
                && warning.Contains("storage.file.data.dir", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ParseJsonWithDiagnostics_PropertiesBagAliases_AreNormalizedAndWarned()
    {
        var report = BeepStreamConfigFile.ParseJsonWithDiagnostics(
            """
            {
              "properties": {
                "storage:file:dataDir": "./from-alias",
                "cluster.replicationFactor": 2
              }
            }
            """);

        Assert.Equal("./from-alias", report.Config.GetString("storage.file.data.dir"));
        Assert.Equal(2, report.Config.GetInt("cluster.replication.factor"));
        Assert.Contains(report.Warnings, warning =>
            warning.Contains("storage:file:dataDir", StringComparison.OrdinalIgnoreCase)
            && warning.Contains("storage.file.data.dir", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_WhenFileStorageIsInferred_FileSettingsStillRequireDataDirectory()
    {
        var config = new BeepStreamConfigFile();
        config.Set("storage.file.segment.max.bytes", "4096");

        var issues = config.Validate();

        Assert.Contains(issues, issue =>
            issue.Contains("File storage settings require storage.file.data.dir", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_FileStorageSettings_RequirePositiveNumbersAndConsistentOrdering()
    {
        var config = new BeepStreamConfigFile();
        config.Set("storage.provider", "file");
        config.Set("storage.file.data.dir", "./data");
        config.Set("storage.file.segment.max.bytes", "0");
        config.Set("storage.file.index.interval", "-1");

        var issues = config.Validate();

        Assert.Contains(issues, issue =>
            issue.Contains("storage.file.segment.max.bytes", StringComparison.OrdinalIgnoreCase)
            && issue.Contains("positive integer", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, issue =>
            issue.Contains("storage.file.index.interval", StringComparison.OrdinalIgnoreCase)
            && issue.Contains("positive integer", StringComparison.OrdinalIgnoreCase));

        config.Set("storage.file.segment.max.bytes", "1024");
        config.Set("storage.file.index.interval", "2048");

        issues = config.Validate();

        Assert.Contains(issues, issue =>
            issue.Contains("storage.file.index.interval", StringComparison.OrdinalIgnoreCase)
            && issue.Contains("less than or equal", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void NodeConfigRecordRoundTrip_PreservesExtraCanonicalProperties()
    {
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", "node-b");
        config.SetNormalized("role", "ControllerBroker");
        config.SetNormalized("storageProvider", "sqlite");
        config.SetNormalized("storage:sqlite:connectionString", "Data Source=./node.db");
        config.Set("cluster.seeds", "http://localhost:9090");
        config.Set("cluster.replication.factor", 3);
        config.Set("http.enabled", true);
        config.Set("http.port", 9191);
        config.Set("checkpoint.provider", "redis");
        config.Set("node.display.name", "Primary node");

        var record = config.ToNodeConfigRecord();

        Assert.Equal("node-b", record.NodeId);
        Assert.Equal("sqlite", record.StorageProvider);
        Assert.Equal("Data Source=./node.db", record.StorageConnectionString);
        Assert.Equal(9191, record.Port);
        Assert.NotNull(record.Extra);
        Assert.Equal("redis", record.Extra!["checkpoint.provider"]);
        Assert.Equal("Primary node", record.Extra["node.display.name"]);

        var roundTripped = BeepStreamConfigFile.FromNodeConfigRecord(record);
        Assert.Equal("node-b", roundTripped.GetString("node.id"));
        Assert.Equal("sqlite", roundTripped.GetString("storage.provider"));
        Assert.Equal("Data Source=./node.db", roundTripped.GetString("storage.sqlite.connection.string"));
        Assert.Equal("redis", roundTripped.GetString("checkpoint.provider"));
        Assert.Equal("Primary node", roundTripped.GetString("node.display.name"));
        Assert.Equal(9191, roundTripped.GetInt("http.port"));
    }

    [Fact]
    public void NodeConfigRecordRoundTrip_NormalizesTypedRoleCasing()
    {
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", "node-role-case");
        config.SetNormalized("role", "controllerbroker");

        var record = config.ToNodeConfigRecord();

        Assert.Equal(NodeRole.ControllerBroker, record.RoleKind);
        Assert.Equal("ControllerBroker", record.Role);

        var roundTripped = BeepStreamConfigFile.FromNodeConfigRecord(record);

        Assert.Equal("ControllerBroker", roundTripped.GetString("node.role"));
    }

    [Fact]
    public void NodeConfigRecordRoundTrip_PreservesClusterIdentityAndEndpoint()
    {
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", "node-identity");
        config.SetNormalized("endpoint", "http://localhost:9444");
        config.SetNormalized("cluster.id", "cluster-identity");
        config.SetNormalized("role", "Broker");

        var record = config.ToNodeConfigRecord();

        Assert.Equal("cluster-identity", record.ClusterId);
        Assert.Equal("http://localhost:9444", record.AdvertisedEndpoint);

        var roundTripped = BeepStreamConfigFile.FromNodeConfigRecord(record);

        Assert.Equal("cluster-identity", roundTripped.GetString("cluster.id"));
        Assert.Equal("http://localhost:9444", roundTripped.GetString("node.endpoint"));

        var reparsed = BeepStreamConfigFile.ParseJson(roundTripped.ToJson());

        Assert.Equal("cluster-identity", reparsed.GetString("cluster.id"));
        Assert.Equal("http://localhost:9444", reparsed.GetString("node.endpoint"));
    }

    [Fact]
    public void FromNodeConfigRecord_FileProviderLegacyConnectionString_FallsBackToDataDirectory()
    {
        var record = new NodeConfigRecord
        {
            NodeId = "node-file-legacy",
            StorageProvider = "file",
            StorageConnectionString = "./legacy-node-data",
            Extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["checkpoint.provider"] = "redis",
            },
        };

        var config = BeepStreamConfigFile.FromNodeConfigRecord(record);

        Assert.Equal("node-file-legacy", config.GetString("node.id"));
        Assert.Equal("file", config.GetString("storage.provider"));
        Assert.Equal("./legacy-node-data", config.GetString("storage.file.data.dir"));
        Assert.Equal("redis", config.GetString("checkpoint.provider"));
    }

    [Fact]
    public void FromNodeConfigRecord_FileProviderExtraAlias_PreservesMigratedDataDirectory()
    {
        var record = new NodeConfigRecord
        {
            NodeId = "node-file-extra",
            StorageProvider = "file",
            Extra = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["storage.file.connectionString"] = "./alias-backed-dir",
            },
        };

        var config = BeepStreamConfigFile.FromNodeConfigRecord(record);

        Assert.Equal("./alias-backed-dir", config.GetString("storage.file.data.dir"));
    }

    [Fact]
    public void ToStreamingOptions_PreservesClusterId()
    {
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", "node-runtime-options");
        config.SetNormalized("cluster.id", "cluster-runtime-options");
        config.SetNormalized("role", "Broker");

        var options = config.ToStreamingOptions();

        Assert.Equal("cluster-runtime-options", options.ClusterId);
    }

    [Theory]
    [InlineData("nodeId", "node.id")]
    [InlineData("storageProvider", "storage.provider")]
    [InlineData("storage:sqlite:connectionString", "storage.sqlite.connection.string")]
    [InlineData("storage:file:dataDir", "storage.file.data.dir")]
    [InlineData("metricsPort", "node.metrics.port")]
    [InlineData("endpoint", "node.endpoint")]
    [InlineData("clusterId", "cluster.id")]
    [InlineData("cluster.replicationFactor", "cluster.replication.factor")]
    public void NormalizeKey_MapsLegacyAliases(string rawKey, string expected)
    {
        Assert.Equal(expected, BeepStreamConfigFile.NormalizeKey(rawKey));
    }

    [Fact]
    public async Task CreateEffective_MergesNodeFileThenAppliesHostOverrides()
    {
        var root = CreateTempDirectory();
        try
        {
            var path = Path.Combine(root, "beep-node.json");
            var fileConfig = new BeepStreamConfigFile();
            fileConfig.SetNormalized("nodeId", "node-from-file");
            fileConfig.SetNormalized("storageProvider", "file");
            fileConfig.SetNormalized("storage:file:dataDir", "./from-file");
            fileConfig.Set("checkpoint.provider", "sqlite");
            await fileConfig.SaveJsonAsync(path);

            var overrides = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["storageProvider"] = "sqlite",
                ["storage:sqlite:connectionString"] = "Data Source=./override.db",
                ["nodeId"] = "node-from-override",
            };

            var effective = BeepStreamHostConfiguration.CreateEffective(
                key => overrides.TryGetValue(key, out var value) ? value : null,
                new[] { path });

            Assert.Equal("node-from-override", effective.GetString("node.id"));
            Assert.Equal("sqlite", effective.GetString("storage.provider"));
            Assert.Equal("./from-file", effective.GetString("storage.file.data.dir"));
            Assert.Equal("Data Source=./override.db", effective.GetString("storage.sqlite.connection.string"));
            Assert.Equal("sqlite", effective.GetString("checkpoint.provider"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task CreateEffective_MergesMultipleNodeFilesInDeclaredOrder_AndRoundTripsCanonicalReload()
    {
        var root = CreateTempDirectory();
        try
        {
            var basePath = Path.Combine(root, "beep-node-base.json");
            var overridePath = Path.Combine(root, "beep-node-override.json");
            var effectivePath = Path.Combine(root, "beep-node-effective.json");

            var baseConfig = new BeepStreamConfigFile();
            baseConfig.SetNormalized("nodeId", "node-from-base");
            baseConfig.SetNormalized("displayName", "Base Node");
            baseConfig.SetNormalized("storageProvider", "file");
            baseConfig.SetNormalized("storage:file:dataDir", "./base-data");
            baseConfig.Set("checkpoint.provider", "sqlite");
            await baseConfig.SaveJsonAsync(basePath);

            var overrideConfig = new BeepStreamConfigFile();
            overrideConfig.SetNormalized("nodeId", "node-from-override");
            overrideConfig.SetNormalized("displayName", "Override Node");
            overrideConfig.SetNormalized("storageProvider", "file");
            overrideConfig.SetNormalized("storage:file:dataDir", "./override-data");
            overrideConfig.Set("cluster.seeds", "http://localhost:9095");
            overrideConfig.Set("cluster.replication.factor", 2);
            await overrideConfig.SaveJsonAsync(overridePath);

            var effective = BeepStreamHostConfiguration.CreateEffective(
                _ => null,
                new[] { basePath, overridePath });

            await effective.SaveJsonAsync(effectivePath);
            var reloaded = await BeepStreamConfigFile.LoadJsonAsync(effectivePath);

            Assert.Equal("node-from-override", reloaded.GetString("node.id"));
            Assert.Equal("Override Node", reloaded.GetString("node.display.name"));
            Assert.Equal("file", reloaded.GetString("storage.provider"));
            Assert.Equal("./override-data", reloaded.GetString("storage.file.data.dir"));
            Assert.Equal("sqlite", reloaded.GetString("checkpoint.provider"));
            Assert.Equal("http://localhost:9095", reloaded.GetString("cluster.seeds"));
            Assert.Equal(2, reloaded.GetInt("cluster.replication.factor"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task ToStreamingOptions_AndRuntimeFactory_PreserveConfiguredNodeRole()
    {
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", "node-role");
        config.SetNormalized("role", "Broker");
        config.SetNormalized("storageProvider", "memory");

        var options = config.ToStreamingOptions();

        Assert.Equal(NodeRole.Broker, options.Role);

        var runtime = BeepStreamRuntimeFactory.Create(config);
        try
        {
            Assert.Equal("node-role", runtime.Node.NodeId);
            Assert.Equal(NodeRole.Broker, runtime.Node.Role);
        }
        finally
        {
            await runtime.Node.DisposeAsync();
        }
    }

    [Fact]
    public async Task SaveNodeConfigAsync_PersistsCanonicalConfigWithoutDroppingExtraProperties()
    {
        var repository = new InMemoryNodeRepository();
        await repository.UpsertNodeAsync(new RemoteNodeInfo
        {
            NodeId = "node-c",
            Url = "http://localhost:9093",
            Role = "Broker",
            Label = "Node C",
            Status = "configured",
        });

        var manager = new NodeAdminManager(repository, new System.Net.Http.HttpClient());
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", "node-c");
        config.SetNormalized("role", "Broker");
        config.SetNormalized("storageProvider", "sqlite");
        config.SetNormalized("storage:sqlite:connectionString", "Data Source=./node-c.db");
        config.Set("cluster.enabled", true);
        config.Set("cluster.seeds", "http://localhost:9093");
        config.Set("cluster.replication.factor", 2);
        config.Set("checkpoint.provider", "redis");
        config.Set("node.display.name", "Node C");

        var result = await manager.SaveNodeConfigAsync("node-c", config);

        Assert.True(result.Success);

        var record = await repository.GetNodeConfigAsync("node-c");
        Assert.NotNull(record);
        Assert.Equal("sqlite", record!.StorageProvider);
        Assert.Equal("Data Source=./node-c.db", record.StorageConnectionString);
        Assert.NotNull(record.Extra);
        Assert.Equal("redis", record.Extra!["checkpoint.provider"]);
        Assert.Equal("Node C", record.Extra["node.display.name"]);

        var roundTripped = BeepStreamConfigFile.FromNodeConfigRecord(record);
        Assert.Equal("redis", roundTripped.GetString("checkpoint.provider"));
        Assert.Equal("Node C", roundTripped.GetString("node.display.name"));
        Assert.Equal("http://localhost:9093", roundTripped.GetString("cluster.seeds"));
    }

    [Fact]
    public async Task SetNodeRoleAsync_NormalizesKnownRoles_AndRejectsUnknownValues()
    {
        var repository = new InMemoryNodeRepository();
        await repository.UpsertNodeAsync(new RemoteNodeInfo
        {
            NodeId = "node-role-admin",
            Url = "http://localhost:9094",
            Role = "Broker",
            Label = "Node Role Admin",
            Status = "configured",
        });

        var manager = new NodeAdminManager(repository, new System.Net.Http.HttpClient());

        var updated = await manager.SetNodeRoleAsync("node-role-admin", "controllerbroker");

        Assert.True(updated.Success);
        Assert.Equal("ControllerBroker", (await repository.GetNodeConfigAsync("node-role-admin"))!.Role);
        Assert.Equal("ControllerBroker", (await repository.GetNodeAsync("node-role-admin"))!.Role);

        var invalid = await manager.SetNodeRoleAsync("node-role-admin", "leaderish");

        Assert.False(invalid.Success);
        Assert.Contains("must be one of", invalid.Error ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateInMemoryCluster_StampsClusterIdIntoRuntimeNode()
    {
        var cluster = Assert.IsType<BeepStreamingCluster>(
            BeepStreaming.CreateInMemoryCluster(nodeCount: 1, replicationFactor: 1, clusterId: "cluster-runtime"));

        try
        {
            await cluster.StartAsync();

            var node = Assert.IsType<BeepStreamingNode>(Assert.Single(cluster.Nodes));
            Assert.Equal("cluster-runtime", node.ClusterId);
            Assert.Equal(NodeMembershipState.Active, node.MembershipState);
            Assert.True(node.Incarnation > 0);
        }
        finally
        {
            await cluster.DisposeAsync();
        }
    }

    [Fact]
    public async Task RestartNodeAsync_PreservesNodeIdentity_AndIncrementsIncarnation()
    {
        var cluster = Assert.IsType<BeepStreamingCluster>(
            BeepStreaming.CreateInMemoryCluster(nodeCount: 1, replicationFactor: 1, clusterId: "cluster-restart"));

        try
        {
            await cluster.StartAsync();

            var original = Assert.IsType<BeepStreamingNode>(Assert.Single(cluster.Nodes));
            var originalNodeId = original.NodeId;
            var originalIncarnation = original.Incarnation;

            var restartedNode = Assert.IsType<BeepStreamingNode>(
                await cluster.RestartNodeAsync(originalNodeId));

            Assert.Equal(originalNodeId, restartedNode.NodeId);
            Assert.Equal("cluster-restart", restartedNode.ClusterId);
            Assert.Equal(NodeMembershipState.Active, restartedNode.MembershipState);
            Assert.True(restartedNode.Incarnation > originalIncarnation);
            Assert.Equal(restartedNode.NodeId, Assert.IsType<BeepStreamingNode>(Assert.Single(cluster.Nodes)).NodeId);
        }
        finally
        {
            await cluster.DisposeAsync();
        }
    }

    [Fact]
    public async Task StopAsync_TransitionsLiveNodesToStoppedMembershipState()
    {
        var cluster = Assert.IsType<BeepStreamingCluster>(
            BeepStreaming.CreateInMemoryCluster(nodeCount: 2, replicationFactor: 1, clusterId: "cluster-stop"));

        try
        {
            await cluster.StartAsync();

            Assert.All(cluster.Nodes, node =>
            {
                var runtimeNode = Assert.IsType<BeepStreamingNode>(node);
                Assert.Equal(NodeMembershipState.Active, runtimeNode.MembershipState);
                Assert.Equal(NodeStatus.Running, runtimeNode.Status);
            });

            await cluster.StopAsync();

            Assert.Equal(ClusterStatus.Stopped, cluster.Status);
            Assert.All(cluster.Nodes, node =>
            {
                var runtimeNode = Assert.IsType<BeepStreamingNode>(node);
                Assert.Equal(NodeMembershipState.Stopped, runtimeNode.MembershipState);
                Assert.Equal(NodeStatus.Stopped, runtimeNode.Status);
            });
        }
        finally
        {
            await cluster.DisposeAsync();
        }
    }

    [Fact]
    public async Task RuntimeFactory_Create_PreservesClusterIdOnRuntimeNode()
    {
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", "node-runtime-factory");
        config.SetNormalized("cluster.id", "cluster-runtime-factory");
        config.SetNormalized("role", "Broker");
        config.SetNormalized("storageProvider", "memory");

        var runtime = BeepStreamRuntimeFactory.Create(config);

        try
        {
            Assert.Equal("cluster-runtime-factory", runtime.Node.ClusterId);
        }
        finally
        {
            await runtime.Node.DisposeAsync();
        }
    }

    [Fact]
    public async Task RemoteNodeClient_ProbeAsync_ReadsClusterIdMembershipStateAndIncarnationFromInfoResponse()
    {
        using var handler = new StubHttpMessageHandler(request =>
        {
            if (request.RequestUri?.AbsolutePath == "/info")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """
                        {
                          "nodeId": "node-probe",
                          "clusterId": "cluster-probe",
                                                    "membershipState": "Active",
                                                    "incarnation": 7,
                          "role": "Broker",
                          "status": "Running",
                          "topicCount": 3,
                          "uptimeTicks": 123,
                          "version": "1.0.0"
                        }
                        """,
                        Encoding.UTF8,
                        "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var httpClient = new HttpClient(handler);
        using var client = new RemoteNodeClient(httpClient);

        var info = await client.ProbeAsync("http://localhost:9199");

        Assert.NotNull(info);
        Assert.Equal("cluster-probe", info!.ClusterId);
        Assert.Equal(NodeMembershipState.Active, info.MembershipStateKind);
        Assert.Equal(7, info.Incarnation);
        Assert.Equal("Broker", info.Role);
    }

    [Fact]
    public async Task RequestAddOrphanWithAcceptanceAsync_ReturnsAcceptedIncarnation_AndUpdatesProjection()
    {
        var runtime = BeepStreamRuntimeFactory.Create(new BeepStreamingOptions
        {
            InstanceId = "leader-join-test",
            Role = NodeRole.ControllerBroker,
        });

        var registry = new InMemoryNodeRegistry();
        var port = GetFreeTcpPort();
        var leaderUrl = $"http://localhost:{port}";
        var server = new NodeInfoServer(
            runtime.Node,
            registry,
            (spec, _) => Task.FromResult(new NodeJoinAcceptance
            {
                Accepted = true,
                NodeId = spec.NodeId,
                ClusterId = spec.ClusterId,
                Role = spec.Role,
                MembershipState = NodeMembershipState.Active.ToString(),
                Incarnation = 11,
                LeaderNodeId = runtime.Node.NodeId,
                LeaderUrl = leaderUrl,
            }));

        try
        {
            await server.StartAsync(port);

            using var client = new RemoteNodeClient(new System.Net.Http.HttpClient());
            var accepted = await client.RequestAddOrphanWithAcceptanceAsync(
                leaderUrl,
                "node-joiner",
                "Broker",
                "http://localhost:9197",
                "cluster-join");

            Assert.True(accepted.Accepted);
            Assert.Equal(11, accepted.Incarnation);
            Assert.Equal(NodeMembershipState.Active, accepted.MembershipStateKind);

            var projection = registry.Get("node-joiner");
            Assert.NotNull(projection);
            Assert.Equal("cluster-join", projection!.ClusterId);
            Assert.Equal(11, projection.Incarnation);
            Assert.Equal(NodeMembershipState.Active, projection.MembershipStateKind);
        }
        finally
        {
            await server.DisposeAsync();
            await runtime.Node.DisposeAsync();
        }
    }

    [Fact]
    public async Task RegisterNodeAsync_PersistsClusterIdentityAndAdvertisedEndpoint()
    {
        var repository = new InMemoryNodeRepository();
        var manager = new NodeAdminManager(repository, new System.Net.Http.HttpClient());

        var result = await manager.RegisterNodeAsync(new NodeSpec
        {
            NodeId = "node-identity-admin",
            ClusterId = "cluster-admin",
            AdvertisedEndpoint = "http://localhost:9194",
            Role = "Broker",
            Port = 9194,
            StorageProvider = "memory",
        });

        Assert.True(result.Success);

        var record = await repository.GetNodeConfigAsync("node-identity-admin");
        Assert.NotNull(record);
        Assert.Equal("cluster-admin", record!.ClusterId);
        Assert.Equal("http://localhost:9194", record.AdvertisedEndpoint);

        var projection = await repository.GetNodeAsync("node-identity-admin");
        Assert.NotNull(projection);
        Assert.Equal("cluster-admin", projection!.ClusterId);
        Assert.Equal("http://localhost:9194", projection.AdvertisedEndpoint);
    }

    [Fact]
    public void ToEnvironmentVariables_UsesCanonicalNestedEnvNames()
    {
        var config = new BeepStreamConfigFile();
        config.SetNormalized("nodeId", "node-env");
        config.SetNormalized("storageProvider", "sqlite");
        config.SetNormalized("storage:sqlite:connectionString", "Data Source=/data/node.db");
        config.Set("cluster.replication.factor", 2);
        config.Set("http.health.enabled", true);
        config.Set("checkpoint.provider", "redis");

        var environment = config.ToEnvironmentVariables();

        Assert.Equal("node-env", environment["BEEP_NODE__ID"]);
        Assert.Equal("sqlite", environment["BEEP_STORAGE__PROVIDER"]);
        Assert.Equal("Data Source=/data/node.db", environment["BEEP_STORAGE__SQLITE__CONNECTION__STRING"]);
        Assert.Equal("2", environment["BEEP_CLUSTER__REPLICATION__FACTOR"]);
        Assert.Equal("true", environment["BEEP_HTTP__HEALTH__ENABLED"]);
        Assert.Equal("redis", environment["BEEP_CHECKPOINT__PROVIDER"]);
    }

    [Fact]
    public void NodeRuntimeProfileConfigMapper_BuildConfig_UsesCanonicalStorageAndRuntimeKeys()
    {
        var profile = new NodeRuntimeProfileDefinition(
            NodeId: "node-profile",
            DisplayName: "Profile Node",
            Role: "ControllerBroker",
            StorageProvider: "sqlite",
            StorageConnectionOrDataDir: "Data Source=./node.db",
            ClusterEnabled: true,
            ClusterSeeds: new[] { "node-01:9090", " node-02:9090 " },
            ReplicationFactor: 2,
            HttpEnabled: true,
            HttpPort: 9090,
            HealthEnabled: true);

        var config = NodeRuntimeProfileConfigMapper.BuildConfig(profile);

        Assert.Equal("node-profile", config.GetString("node.id"));
        Assert.Equal("Profile Node", config.GetString("node.display.name"));
        Assert.Equal("ControllerBroker", config.GetString("node.role"));
        Assert.Equal("sqlite", config.GetString("storage.provider"));
        Assert.Equal("Data Source=./node.db", config.GetString("storage.sqlite.connection.string"));
        Assert.Equal("node-01:9090,node-02:9090", config.GetString("cluster.seeds"));
        Assert.True(config.GetBool("cluster.enabled"));
        Assert.Equal(2, config.GetInt("cluster.replication.factor"));
        Assert.True(config.GetBool("http.enabled"));
        Assert.Equal(9090, config.GetInt("http.port"));
        Assert.True(config.GetBool("http.health.enabled"));
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-config-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static int GetFreeTcpPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_handler(request));
    }

    private sealed class InMemoryNodeRepository : INodeRepository
    {
        private readonly Dictionary<string, RemoteNodeInfo> _nodes = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, NodeConfigRecord> _configs = new(StringComparer.OrdinalIgnoreCase);

        public int ProbeIntervalSeconds => 30;

        public int ProbeTimeoutSeconds => 5;

        public int Count => _nodes.Count;

        public void Register(RemoteNodeInfo node) => _nodes[node.NodeId] = node;

        public bool Unregister(string nodeId)
        {
            _configs.Remove(nodeId);
            return _nodes.Remove(nodeId);
        }

        public void UpdateStatus(string nodeId, string status, int topicCount, TimeSpan uptime)
        {
            if (_nodes.TryGetValue(nodeId, out var node))
            {
                node.Status = status;
                node.TopicCount = topicCount;
                node.Uptime = uptime;
            }
        }

        public RemoteNodeInfo? Get(string nodeId)
            => _nodes.TryGetValue(nodeId, out var node) ? node : null;

        public IReadOnlyList<RemoteNodeInfo> GetAll() => _nodes.Values.ToList();

        public IReadOnlyList<RemoteNodeInfo> GetLeaders()
            => _nodes.Values.Where(node => string.Equals(node.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase)).ToList();

        public IReadOnlyList<RemoteNodeInfo> GetOrphans()
            => _nodes.Values.Where(node => string.IsNullOrWhiteSpace(node.LeaderUrl)
                                        && !string.Equals(node.Role, "ControllerBroker", StringComparison.OrdinalIgnoreCase)).ToList();

        public bool Contains(string nodeId) => _nodes.ContainsKey(nodeId);

        public Task EnsureInitializedAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task<IReadOnlyList<RemoteNodeInfo>> GetAllNodesAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<RemoteNodeInfo>>(GetAll());

        public Task<RemoteNodeInfo?> GetNodeAsync(string nodeId, CancellationToken ct = default)
            => Task.FromResult(Get(nodeId));

        public Task UpsertNodeAsync(RemoteNodeInfo node, CancellationToken ct = default)
        {
            _nodes[node.NodeId] = node;
            return Task.CompletedTask;
        }

        public Task<bool> RemoveNodeAsync(string nodeId, CancellationToken ct = default)
            => Task.FromResult(Unregister(nodeId));

        public Task UpdateNodeStatusAsync(string nodeId, string status, int topicCount, TimeSpan uptime, CancellationToken ct = default)
        {
            UpdateStatus(nodeId, status, topicCount, uptime);
            return Task.CompletedTask;
        }

        public Task<bool> NodeExistsAsync(string nodeId, CancellationToken ct = default)
            => Task.FromResult(Contains(nodeId));

        public Task<NodeConfigRecord?> GetNodeConfigAsync(string nodeId, CancellationToken ct = default)
            => Task.FromResult(_configs.TryGetValue(nodeId, out var config) ? config : null);

        public Task SaveNodeConfigAsync(string nodeId, NodeConfigRecord config, CancellationToken ct = default)
        {
            _configs[nodeId] = config;
            return Task.CompletedTask;
        }

        public Task<bool> RemoveNodeConfigAsync(string nodeId, bool archive = false, CancellationToken ct = default)
            => Task.FromResult(_configs.Remove(nodeId));

        public string? GetNodeConfigPath(string nodeId) => null;
    }
}
