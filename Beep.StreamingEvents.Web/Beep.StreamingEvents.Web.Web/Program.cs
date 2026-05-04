using Beep.StreamingEvents.Web.Web.Components;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Contracts.Admin;
using Beep.StreamingEvents.Web.Contracts.Runtime;
using Beep.StreamingEvents.Web.Web.Services;
using Beep.StreamingEvents.Web.Web.Services.Alerts;
using Beep.StreamingEvents.Web.Web.Services.Cluster;
using Beep.StreamingEvents.Web.Web.Services.Dashboard;
using Beep.StreamingEvents.Web.Web.Services.Messages;
using Beep.StreamingEvents.Web.Web.Services.Metrics;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using Beep.StreamingEvents.Web.Web.Services.Setup;
using Beep.StreamingEvents.Web.Web.Services.SignalR;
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

// Typed HTTP client for the ApiService (with Aspire service discovery + resilience).
builder.Services.AddBeepHttpClients();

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
builder.Services.AddScoped<IDashboardPreferenceService, DashboardPreferenceService>();
builder.Services.AddScoped<IMetricsHistoryService, MetricsHistoryService>();
builder.Services.AddScoped<IAlertRulesDomainService, AlertRulesDomainService>();
builder.Services.AddScoped<IMetricsDomainService, MetricsDomainService>();
builder.Services.AddScoped<IClusterTopologyDomainService, ClusterTopologyDomainService>();
builder.Services.AddScoped<IExportPageService, ExportPageService>();
builder.Services.AddScoped<IMessageTailingService, MessageTailingService>();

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
