using Beep.StreamingEvents.Web.Web.Components;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Contracts.Admin;
using Beep.StreamingEvents.Web.Contracts.Runtime;
using Beep.StreamingEvents.Web.Web.Services;
using Beep.StreamingEvents.Web.Web.Services.Alerts;
using Beep.StreamingEvents.Web.Web.Services.Auth;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Cluster;
using Beep.StreamingEvents.Web.Web.Services.Encryption;
using Beep.StreamingEvents.Web.Web.Services.Functions;
using Beep.StreamingEvents.Web.Web.Services.KvObjectStore;
using Beep.StreamingEvents.Web.Web.Services.Messages;
using Beep.StreamingEvents.Web.Web.Services.Metrics;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using Beep.StreamingEvents.Web.Web.Services.Security;
using Beep.StreamingEvents.Web.Web.Services.Setup;
using Beep.StreamingEvents.Web.Web.Services.SignalR;
using Beep.StreamingEvents.Web.Web.Services.Tools;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Beep.StreamingEvents.Web.Web.Infrastructure.Http;
using Beep.StreamingEvents.Web.Web.Infrastructure.Auth;
using Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;
using Fluxor;
using Fluxor.Blazor.Web.ReduxDevTools;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// Blazor Server with interactive server components.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// MudBlazor UI framework.
builder.Services.AddMudServices();

// Fluxor state management (Redux DevTools available in development).
builder.Services.AddFluxor(o =>
{
    o.ScanAssemblies(typeof(Program).Assembly);
    if (builder.Environment.IsDevelopment())
        o.UseReduxDevTools();
});

// Typed HTTP client for the ApiService (with Aspire service discovery + local-dev fallback).
builder.Services.AddBeepHttpClients(builder.Configuration);

// Notification service.
builder.Services.AddScoped<INotificationService, MudNotificationService>();
#pragma warning disable EXTEXP0001
builder.Services.AddHttpClient<NodeWizardConnectivityService>(client =>
    client.Timeout = TimeSpan.FromSeconds(5))
    .RemoveAllResilienceHandlers();
builder.Services.AddScoped<NodeWizardStorageValidationService>();
builder.Services.AddScoped<INodeWizardSmokeTestClient, NodeWizardSmokeTestAdminClient>();
builder.Services.AddScoped<NodeWizardSmokeTestService>();

// Named HttpClient for the SignalR hub connection — no Polly, SignalR manages its own reconnect.
builder.Services.AddHttpClient("signalr-hub")
    .RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001

// SignalR hub connection service (scoped so each circuit gets its own connection).
builder.Services.AddScoped<IStreamingHubService, StreamingHubService>();

// ── Page domain services — one per Blazor circuit ────────────────────
builder.Services.AddScoped<IPollingPageService, PollingPageService>();
builder.Services.AddScoped<IMetricsHistoryService, MetricsHistoryService>();
builder.Services.AddScoped<IAlertRulesDomainService, AlertRulesDomainService>();
builder.Services.AddScoped<IAdminAccessPageService, AdminAccessPageService>();
builder.Services.AddScoped<IAdminAccessWorkflowDomainService, AdminAccessWorkflowDomainService>();
builder.Services.AddScoped<IBeginnerConsumersPageService, BeginnerConsumersPageService>();
builder.Services.AddScoped<IBeginnerConsumersDomainService, BeginnerConsumersDomainService>();
builder.Services.AddScoped<IBeginnerDlqPageService, BeginnerDlqPageService>();
builder.Services.AddScoped<IBeginnerDlqDomainService, BeginnerDlqDomainService>();
builder.Services.AddScoped<IBeginnerHomePageService, BeginnerHomePageService>();
builder.Services.AddScoped<IBeginnerHomeDomainService, BeginnerHomeDomainService>();
builder.Services.AddScoped<IBeginnerOutboxPageService, BeginnerOutboxPageService>();
builder.Services.AddScoped<IBeginnerOutboxDomainService, BeginnerOutboxDomainService>();
builder.Services.AddScoped<IBeginnerReliabilityDashboardPageService, BeginnerReliabilityDashboardPageService>();
builder.Services.AddScoped<IBeginnerReliabilityDashboardDomainService, BeginnerReliabilityDashboardDomainService>();
builder.Services.AddScoped<IBeginnerSagaPageService, BeginnerSagaPageService>();
builder.Services.AddScoped<IBeginnerSagaDomainService, BeginnerSagaDomainService>();
builder.Services.AddScoped<IBeginnerSchemasPageService, BeginnerSchemasPageService>();
builder.Services.AddScoped<IBeginnerSchemasDomainService, BeginnerSchemasDomainService>();
builder.Services.AddScoped<IBeginnerTopicsPageService, BeginnerTopicsPageService>();
builder.Services.AddScoped<IBeginnerTopicsDomainService, BeginnerTopicsDomainService>();
builder.Services.AddScoped<IMetricsDomainService, MetricsDomainService>();
builder.Services.AddScoped<IClusterTopologyDomainService, ClusterTopologyDomainService>();
builder.Services.AddScoped<IClusterNodeDomainService, ClusterNodeDomainService>();
builder.Services.AddScoped<IDiagnosticsWorkflowDomainService, DiagnosticsWorkflowDomainService>();
builder.Services.AddScoped<IEncryptionPageService, EncryptionPageService>();
builder.Services.AddScoped<IEncryptionWorkflowDomainService, EncryptionWorkflowDomainService>();
builder.Services.AddScoped<IFunctionCatalogDomainService, FunctionCatalogDomainService>();
builder.Services.AddScoped<IKvObjectStoreDomainService, KvObjectStoreDomainService>();
builder.Services.AddScoped<IImportExportWorkflowDomainService, ImportExportWorkflowDomainService>();
builder.Services.AddScoped<IExportPageService, ExportPageService>();
builder.Services.AddScoped<IMessageTailingService, MessageTailingService>();
builder.Services.AddScoped<IMessageBrowserDomainService, MessageBrowserDomainService>();
builder.Services.AddScoped<IMessageProducerDomainService, MessageProducerDomainService>();
builder.Services.AddScoped<ISecurityOverviewPageService, SecurityOverviewPageService>();
builder.Services.AddScoped<ISecurityOverviewDomainService, SecurityOverviewDomainService>();
builder.Services.AddScoped<ISetupStorageStepPageService, SetupStorageStepPageService>();
builder.Services.AddScoped<ISetupStorageStepDomainService, SetupStorageStepDomainService>();
builder.Services.AddScoped<ISetupAdminAccountStepPageService, SetupAdminAccountStepPageService>();
builder.Services.AddScoped<ISetupAdminAccountStepDomainService, SetupAdminAccountStepDomainService>();
builder.Services.AddScoped<ISetupAuthModeStepPageService, SetupAuthModeStepPageService>();
builder.Services.AddScoped<ISetupAuthModeStepDomainService, SetupAuthModeStepDomainService>();
builder.Services.AddScoped<ISetupReviewStepPageService, SetupReviewStepPageService>();
builder.Services.AddScoped<ISetupReviewStepDomainService, SetupReviewStepDomainService>();

// ── UX Mode & Wizard Services (Beginner/Advanced dual-mode UI) ──────
builder.Services.AddScoped<IUIModeService, UIModeService>();
builder.Services.AddScoped<IHelpContentService, HelpContentService>();
builder.Services.AddScoped<ITemplateService, TemplateService>();
builder.Services.AddScoped<IWizardNavigationService, WizardNavigationService>();
builder.Services.AddScoped<IDemoModeService, DemoModeService>();
builder.Services.AddScoped<AdminSetupDraftState>();

// ── Admin typed HTTP clients — no Polly retries, fail fast ──────────────────
#pragma warning disable EXTEXP0001
builder.Services.AddHttpClient<AdminSetupHttpClient>(client =>
    client.BaseAddress = new Uri("https+http://apiservice"))
    .RemoveAllResilienceHandlers();
builder.Services.AddHttpClient<AdminAuthHttpClient>(client =>
    client.BaseAddress = new Uri("https+http://apiservice"))
    .RemoveAllResilienceHandlers();
builder.Services.AddHttpClient<NodeRuntimeProfileHttpClient>(client =>
    client.BaseAddress = new Uri("https+http://apiservice"))
    .RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001

// Admin auth service — scoped (one per Blazor circuit).
builder.Services.AddScoped<AdminAuthService>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseAntiforgery();
app.MapStaticAssets();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapDefaultEndpoints();

app.Run();
