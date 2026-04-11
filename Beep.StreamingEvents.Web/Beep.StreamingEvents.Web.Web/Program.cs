using Beep.StreamingEvents.Web.Web.Components;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Contracts.Admin;
using Beep.StreamingEvents.Web.Contracts.Runtime;
using Beep.StreamingEvents.Web.Web.Services;
using Beep.StreamingEvents.Web.Web.Services.SignalR;
using Beep.StreamingEvents.Web.Web.Infrastructure.Http;
using Beep.StreamingEvents.Web.Web.Infrastructure.Auth;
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

// SignalR hub connection service (scoped so each circuit gets its own connection).
builder.Services.AddScoped<IStreamingHubService, StreamingHubService>();

// ── Admin typed HTTP clients (resolve the Aspire-registered "apiservice" HttpClient) ──
builder.Services.AddHttpClient<AdminSetupHttpClient>(client =>
    client.BaseAddress = new Uri("https+http://apiservice"));
builder.Services.AddHttpClient<AdminAuthHttpClient>(client =>
{
    client.BaseAddress = new Uri("https+http://apiservice");
    // Cookies (refresh token) must be handled by the browser in Blazor Server;
    // credentials are forwarded automatically via the Blazor circuit.
});
builder.Services.AddHttpClient<NodeRuntimeProfileHttpClient>(client =>
    client.BaseAddress = new Uri("https+http://apiservice"));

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
