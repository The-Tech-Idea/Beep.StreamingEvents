using System;
using System.Collections.Generic;
using System.Linq;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class GuidedStarterProfilesRegressionTest
{
    [Fact]
    public void List_IncludesExpectedStarterProfiles_WithExplainability()
    {
        var profiles = NodeRuntimeStarterProfiles.List();

        Assert.Contains(profiles, profile => profile.Id == "local-quickstart" && profile.Recommended);
        Assert.Contains(profiles, profile => profile.Id == "durable-local");
        Assert.Contains(profiles, profile => profile.Id == "small-team-cluster");
        Assert.Contains(profiles, profile => profile.Id == "existing-remote-cluster");
        Assert.All(profiles, profile => Assert.NotEmpty(profile.Explanations));
    }

    [Fact]
    public void CreateDefinition_PreservesIdentityOverrides_WhileKeepingProfileDefaults()
    {
        var profile = NodeRuntimeStarterProfiles.CreateDefinition(
            "durable-local",
            nodeId: "edge-node-17",
            displayName: "Edge Joiner");

        Assert.Equal("edge-node-17", profile.NodeId);
        Assert.Equal("Edge Joiner", profile.DisplayName);
        Assert.Equal("ControllerBroker", profile.Role);
        Assert.Equal("file", profile.StorageProvider);
        Assert.Equal("./beep-data/runtime", profile.StorageConnectionOrDataDir);
        Assert.False(profile.ClusterEnabled);
        Assert.True(profile.HttpEnabled);
    }

    [Fact]
    public void SmallTeamCluster_UsesClusterReadyDefaults()
    {
        var profile = NodeRuntimeStarterProfiles.CreateDefinition("small-team-cluster");
        var clusterSeeds = Assert.IsAssignableFrom<IReadOnlyList<string>>(profile.ClusterSeeds);

        Assert.True(profile.ClusterEnabled);
        Assert.Empty(clusterSeeds);
        Assert.Equal(2, profile.ReplicationFactor);
        Assert.Equal("postgres", profile.StorageProvider);
        Assert.Contains("Host=postgres", profile.StorageConnectionOrDataDir, StringComparison.OrdinalIgnoreCase);
    }
}