using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Admin.Storage;
using TheTechIdea.Beep.StreamandEvents.Admin.Tenants;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class AdminAlertRegressionTest
{
    [Fact]
    public async Task CreateAlertRuleAsync_InvalidDuration_MapsValidationToBadRequest()
    {
        var service = CreateService();
        await using var manager = new AlertManager(new MetricsCollector());

        service.SetAlertManager(manager);
        service.SetAlertAdministrationFacade(new AlertAdministrationFacade(manager, new System.Net.Http.HttpClient()));

        var result = await service.CreateAlertRuleAsync(new AlertRuleCreateViewModel
        {
            Name = "High Lag",
            Metric = "consumer.lag",
            Operator = ">",
            Threshold = 100,
            Duration = "later",
            Severity = "warning",
        });

        Assert.False(result.IsSuccess);
        Assert.Equal(400, result.StatusCode);
        Assert.Contains("Duration", result.ErrorMessage);
    }

    [Fact]
    public async Task CreateAlertRuleAsync_FacadeConfigured_NormalizesRule()
    {
        var service = CreateService();
        await using var manager = new AlertManager(new MetricsCollector());

        service.SetAlertManager(manager);
        service.SetAlertAdministrationFacade(new AlertAdministrationFacade(manager, new System.Net.Http.HttpClient()));

        var result = await service.CreateAlertRuleAsync(new AlertRuleCreateViewModel
        {
            Name = "High Lag",
            Metric = "consumer.lag",
            Operator = ">",
            Threshold = 100,
            Duration = "PT5M",
            Severity = "warn",
        });

        var rules = await service.GetAlertRulesAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal("gt", result.Value!.Operator);
        Assert.Equal("Warning", result.Value.Severity);
        Assert.True(rules.IsSuccess);
        Assert.Single(rules.Value!);
    }

    private static StreamingAdminService CreateService()
    {
        return new StreamingAdminService(
            Substitute.For<IStreamingAdminStorageService>(),
            Substitute.For<IStreamingAdminMessageService>(),
            Substitute.For<IStreamingAdminConsumerService>(),
            Substitute.For<IStreamingAdminSchemaService>(),
            Substitute.For<IStreamingAdminTenantService>(),
            Substitute.For<IStreamingAdminSecurityService>(),
            Substitute.For<IStreamRuntimeReadModel>(),
            Substitute.For<IBrokerAdminClient>(),
            Substitute.For<ISubscriptionAdminService>(),
            Substitute.For<ILogger<StreamingAdminService>>(),
            Substitute.For<ISagaStateStore<object>>(),
            Substitute.For<IStreamStorageProvider>());
    }
}
