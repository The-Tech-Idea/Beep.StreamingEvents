using System;
using System.Linq;
using System.Threading.Tasks;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Admin.Storage;
using TheTechIdea.Beep.StreamandEvents.Admin.Tenants;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class AdminMetricsReliabilityRegressionTest
{
    [Fact]
    public async Task GetCurrentMetricsAsync_ReadsCountersFromRuntimeReadModel()
    {
        var storage = Substitute.For<IStreamStorageProvider>();
        var runtimeReadModel = Substitute.For<IStreamRuntimeReadModel>();
        runtimeReadModel.AllTopics.Returns(new[]
        {
            new TopicDescriptor { TopicName = "orders" },
            new TopicDescriptor { TopicName = "payments" }
        });

        runtimeReadModel.ReadCounter("orders", "published").Returns(12);
        runtimeReadModel.ReadCounter("orders", "consumed").Returns(8);
        runtimeReadModel.ReadCounter("orders", "failed").Returns(2);
        runtimeReadModel.ReadCounter("payments", "published").Returns(3);
        runtimeReadModel.ReadCounter("payments", "consumed").Returns(1);

        var service = CreateService(storage, runtimeReadModel);
        var result = await service.GetCurrentMetricsAsync();

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Contains(result.Value!, metric => metric.Name == "orders.published" && metric.Value == 12);
        Assert.Contains(result.Value!, metric => metric.Name == "orders.consumed" && metric.Value == 8);
        Assert.Contains(result.Value!, metric => metric.Name == "orders.failed" && metric.Value == 2);
        Assert.Contains(result.Value!, metric => metric.Name == "orders.lag" && metric.Value == 0);
        Assert.Contains(result.Value!, metric => metric.Name == "payments.published" && metric.Value == 3);
    }

    [Fact]
    public async Task GetMetricSeriesAsync_ReadsRequestedCounterFromRuntimeReadModel()
    {
        var storage = Substitute.For<IStreamStorageProvider>();
        var runtimeReadModel = Substitute.For<IStreamRuntimeReadModel>();
        runtimeReadModel.AllTopics.Returns(new[]
        {
            new TopicDescriptor { TopicName = "orders" },
            new TopicDescriptor { TopicName = "payments" }
        });

        runtimeReadModel.ReadCounter("orders", "messages_in_per_sec").Returns(18);
        runtimeReadModel.ReadCounter("payments", "messages_in_per_sec").Returns(4);

        var service = CreateService(storage, runtimeReadModel);
        var result = await service.GetMetricSeriesAsync("messages_in_per_sec");

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("messages_in_per_sec", result.Value!.MetricName);
        Assert.Equal(2, result.Value.Points.Count);
        Assert.Equal(new[] { "orders", "payments" }, result.Value.Points.Select(point => point.Label).ToArray());
        Assert.Equal(new[] { 18d, 4d }, result.Value.Points.Select(point => point.Value).ToArray());
    }

    private static StreamingAdminService CreateService(
        IStreamStorageProvider storageProvider,
        IStreamRuntimeReadModel runtimeReadModel)
    {
        return new StreamingAdminService(
            Substitute.For<IStreamingAdminStorageService>(),
            Substitute.For<IStreamingAdminMessageService>(),
            Substitute.For<IStreamingAdminConsumerService>(),
            Substitute.For<IStreamingAdminSchemaService>(),
            Substitute.For<IStreamingAdminTenantService>(),
            Substitute.For<IStreamingAdminSecurityService>(),
            runtimeReadModel,
            Substitute.For<IBrokerAdminClient>(),
            Substitute.For<ISubscriptionAdminService>(),
            new TestLogger<StreamingAdminService>(),
            Substitute.For<ISagaStateStore<object>>(),
            storageProvider);
    }
}