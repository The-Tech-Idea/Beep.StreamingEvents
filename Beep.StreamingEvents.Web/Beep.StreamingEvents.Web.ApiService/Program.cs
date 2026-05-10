using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Admin.Storage;
using TheTechIdea.Beep.StreamandEvents.Admin.Tenants;
using TheTechIdea.Beep.StreamandEvents.Health;
using TheTechIdea.Beep.StreamandEvents.Services;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;
using TheTechIdea.Beep.StreamandEvents.Infrastructure.Audit;
using Beep.StreamingEvents.Web.ApiService.Services;
using Beep.StreamingEvents.Web.ApiService.Endpoints;
using Beep.StreamingEvents.Web.ApiService.Hubs;
using Beep.StreamingEvents.Web.ApiService.Hubs.Broadcasters;
using Beep.StreamingEvents.Web.ApiService.Infrastructure.Auth;
using Beep.StreamingEvents.Web.ApiService.Infrastructure.Health;
using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using Beep.StreamingEvents.Web.ApiService.Administration.Stores;
using Beep.StreamingEvents.Web.ApiService.Administration.Services;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

// Real-time communication hub.
builder.Services.AddSignalR();
builder.Services.Configure<AdminPersistenceOptions>(
    builder.Configuration.GetSection("AdminPersistence"));

var adminPersistence = builder.Configuration
    .GetSection("AdminPersistence")
    .Get<AdminPersistenceOptions>() ?? new AdminPersistenceOptions();
var adminProvider = adminPersistence.GetNormalizedProvider();

var streamConfig = BeepStreamHostConfiguration.CreateEffective(
    key => builder.Configuration[key],
    BeepStreamConfigFile.GetDefaultNodeConfigSearchPaths());
var streamRuntime = BeepStreamRuntimeFactory.Create(
    streamConfig,
    streamConfig.GetString("node.id") ?? builder.Configuration["nodeId"] ?? "api-node");

// ── Streaming engine ──────────────────────────────────────────────────────────
builder.Services.AddSingleton(streamConfig);
builder.Services.AddSingleton(streamRuntime.Node);
builder.Services.AddSingleton<IBeepStreamNode>(sp => sp.GetRequiredService<BeepStreamingNode>());
builder.Services.AddSingleton(streamRuntime.Coordinator);
builder.Services.AddSingleton<IBrokerAdapter>(streamRuntime.BrokerAdapter);
builder.Services.AddSingleton<IEventSerializer>(streamRuntime.Serializer);
builder.Services.AddSingleton<IPayloadStore>(streamRuntime.PayloadStore);
builder.Services.AddSingleton<IStreamStorageProvider>(streamRuntime.StorageProvider);
if (streamRuntime.TierMigrationService is not null)
    builder.Services.AddSingleton<ITierMigrationService>(streamRuntime.TierMigrationService);

builder.Services.AddSingleton<IBrokerAdminClient>(sp => sp.GetRequiredService<EventStreamingCoordinator>().BrokerAdminClient);
builder.Services.AddSingleton<ISubscriptionAdminService>(sp => sp.GetRequiredService<EventStreamingCoordinator>());
builder.Services.AddSingleton<IStreamRuntimeReadModel>(sp => sp.GetRequiredService<EventStreamingCoordinator>());
// ── Node persistence — backend selected via AdminPersistence:Provider ("sqlite"|"json") ──
if (adminProvider == "json")
{
    builder.Services.Configure<NodeRepositoryOptions>(
        builder.Configuration.GetSection("NodeRepository"));
    builder.Services.AddSingleton<JsonFileNodeRepository>();
    builder.Services.AddSingleton<INodeRepository>(
        sp => sp.GetRequiredService<JsonFileNodeRepository>());
    builder.Services.AddSingleton<INodeRegistry>(
        sp => sp.GetRequiredService<JsonFileNodeRepository>());
}
else
{
    builder.Services.AddSingleton<SqliteNodeRepository>();
    builder.Services.AddSingleton<INodeRepository>(
        sp => sp.GetRequiredService<SqliteNodeRepository>());
    builder.Services.AddSingleton<INodeRegistry>(
        sp => sp.GetRequiredService<SqliteNodeRepository>());
}
// Single shared HttpClient used by RemoteNodeClient and NodeAdminManager.
// Registered as a singleton so the socket pool is shared and not exhausted.
// Owned by the DI container — individual services must NOT dispose it.
builder.Services.AddSingleton<System.Net.Http.HttpClient>(_ =>
    new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(10) });

builder.Services.AddSingleton<INodeAdminManager, NodeAdminManager>();
builder.Services.AddSingleton<RemoteNodeClient>();
builder.Services.AddHostedService<NodeRegistrySyncService>();

// ── InMemory store implementations ───────────────────────────────────────────
builder.Services.AddSingleton<IDlqReprocessor, InMemoryDlqReprocessor>();
builder.Services.AddSingleton<IOutboxStore, InMemoryOutboxStore>();
builder.Services.AddSingleton<ISagaStateStore<object>, InMemorySagaStateStore<object>>();
builder.Services.AddSingleton<ISchemaRegistry, InMemoryStreamSchemaRegistry>();
builder.Services.AddSingleton<ITenantStreamRegistry, InMemoryTenantRegistry>();
builder.Services.AddSingleton<ISchemaSubjectCatalog, SchemaSubjectCatalog>();
if (streamRuntime.BrokerAdapter is InMemoryBrokerAdapter inMemoryBroker)
{
    builder.Services.AddSingleton<IConsumerLagMonitor>(_ => new InMemoryLagMonitor(inMemoryBroker));
}
// ── Admin persistence ────────────────────────────────────────────────────────
if (adminProvider == "json")
{
    builder.Services.AddSingleton<IAdminDbContext, JsonAdminDbContext>();
}
else
{
    builder.Services.AddSingleton<IAdminDbContext, SqliteAdminDbContext>();
}
builder.Services.AddSingleton<IAdminSetupStore, AdminSetupStore>();
builder.Services.AddSingleton<IPasswordHasher<AdminUser>, PasswordHasher<AdminUser>>();
builder.Services.AddSingleton<AdminPasswordHasher>();
builder.Services.AddSingleton<IAdminSetupService, AdminSetupService>();
builder.Services.AddSingleton<IAdminLoginService, AdminLoginService>();
// Persistent security stores (replace InMemory):
builder.Services.AddSingleton<IAuditLogStore, PersistentAuditLogStore>();
builder.Services.AddSingleton<IApiKeyStore, PersistentApiKeyStore>();
builder.Services.AddSingleton<IUserStore, PersistentUserStore>();
builder.Services.AddSingleton<IAuthConfigStore, PersistentAuthConfigStore>();
// Audit log housekeeping:
builder.Services.AddHostedService<AuditLogPruningService>();
builder.Services.AddSingleton<IStreamingAdminSecurityService, StreamingAdminSecurityService>();
builder.Services.AddSingleton<IStreamingAdminSchemaService, StreamingAdminSchemaService>();
builder.Services.AddSingleton<IStreamingAdminTenantService, StreamingAdminTenantService>();
builder.Services.AddSingleton<IBackupStore, InMemoryBackupStore>();
builder.Services.AddSingleton<IMigrationStore, InMemoryMigrationStore>();
builder.Services.AddSingleton<IStreamingAdminStorageService>(sp =>
    new StreamingAdminStorageService(
        sp.GetRequiredService<IStreamStorageProvider>(),
        sp.GetRequiredService<IBackupStore>(),
        sp.GetRequiredService<IMigrationStore>(),
        sp.GetRequiredService<ILogger<StreamingAdminService>>()));
builder.Services.AddSingleton<IStreamingAdminMessageService>(sp =>
    new StreamingAdminMessageService(
        sp.GetRequiredService<IStreamStorageProvider>(),
        sp.GetRequiredService<IDlqReprocessor>(),
        sp.GetRequiredService<IOutboxStore>(),
        sp.GetRequiredService<ILogger<StreamingAdminService>>()));
builder.Services.AddSingleton<IStreamingAdminConsumerService>(sp =>
    new StreamingAdminConsumerService(
        sp.GetRequiredService<IBrokerAdminClient>(),
        sp.GetRequiredService<ILogger<StreamingAdminService>>(),
        sp.GetRequiredService<IStreamStorageProvider>()));
builder.Services.AddSingleton<StorageMigrationService>();
builder.Services.AddSingleton<StorageBackupService>();
builder.Services.AddSingleton<StorageRestoreService>();
builder.Services.AddSingleton<IStorageOperationsFacade, StorageOperationsFacade>();
builder.Services.AddSingleton<INodeRuntimeProfileFacade, NodeRuntimeProfileFacade>();
builder.Services.AddSingleton<RetentionEnforcementService>();
builder.Services.AddSingleton<LagCalculatorService>();
builder.Services.AddSingleton<IMetricsCollector, MetricsCollector>();
builder.Services.AddSingleton<AlertManager>();
builder.Services.AddSingleton<IAlertSink>(sp => sp.GetRequiredService<AlertManager>());
builder.Services.AddSingleton<IAlertAdministrationFacade, AlertAdministrationFacade>();

// ── Operational health contributors ─────────────────────────────────────────
builder.Services.AddSingleton<IHealthContributor, StorageHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, ConsumerGroupHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, DlqHealthContributor>();
builder.Services.AddSingleton<IHealthContributor, SystemHealthContributor>();

// ── Admin service ─────────────────────────────────────────────────────────────
// All optional services (INodeAdminManager, IBrokerAdapter, IEventSerializer,
// IPayloadStore, RetentionEnforcementService, LagCalculatorService,
// IStreamWatchdog?, ITierMigrationService?) are injected via the constructor.
builder.Services.AddSingleton<IStreamingAdminService>(sp =>
{
    var admin = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<StreamingAdminService>(sp);
    admin.SetAlertManager(sp.GetRequiredService<AlertManager>());
    admin.SetAlertAdministrationFacade(sp.GetRequiredService<IAlertAdministrationFacade>());

    if (sp.GetService<IBeepStreamCluster>() is BeepStreamingCluster cluster)
        admin.SetNodeLifecycleService(new StreamingAdminNodeLifecycleService(cluster));

    return admin;
});
// ── Event tail tracker (manages per-topic-partition consumer loops for SignalR) ─
builder.Services.AddSingleton<IEventTailTracker, EventTailTracker>();
// ── Demo data — pumps live traffic through the coordinator so the UI has data ─
builder.Services.AddHostedService<DemoDataService>();
if (builder.Environment.IsDevelopment())
    builder.Services.AddHostedService<DevelopmentVisualSeedService>();

// ── SignalR broadcasters ──────────────────────────────────────────────────────
builder.Services.AddHostedService<MetricsBroadcaster>();
builder.Services.AddHostedService<EventTailBroadcaster>();
builder.Services.AddHostedService<NodeStatusBroadcaster>();
builder.Services.AddHostedService<DlqAlertBroadcaster>();

// ── Security – authentication, authorization, audit log ──────────────────────
builder.Services.AddBeepAuthentication(builder.Configuration);

// ── Admin JWT authentication ──────────────────────────────────────────────────
// The JWT secret is read at request time from the admin DB setup state.
// We provide a minimal static fallback here so ASP.NET Core can register
// the handler; the actual secret is validated per-request.
var adminJwtSecret = builder.Configuration["AdminAuth:JwtSecret"] ?? "change-me-before-production-please";
builder.Services.AddAuthentication().AddJwtBearer("AdminJwt", o =>
{
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey         = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(adminJwtSecret)),
        ValidateIssuer           = true,
        ValidIssuer              = "beep-admin",
        ValidateAudience         = true,
        ValidAudience            = "beep-admin",
        ClockSkew                = TimeSpan.FromMinutes(1),
    };
});
builder.Services.AddAuthorization(o =>
    o.AddPolicy("AdminPolicy", p =>
        p.AddAuthenticationSchemes("AdminJwt")
         .RequireAuthenticatedUser()
         .RequireRole("admin", "operator")));

// ── CORS – allow the Blazor frontend ─────────────────────────────────────────
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.WithOrigins("https+http://webfrontend")
     .AllowAnyHeader()
     .AllowAnyMethod()
     .AllowCredentials()));

// ── Beep health checks ────────────────────────────────────────────────────────
builder.Services.AddHealthChecks().AddBeepHealthChecks();

var app = builder.Build();

// Ensure the chosen node repository (SQLite or JSON-file) is initialised before any
// background services or request handlers try to use it.
app.Lifetime.ApplicationStarted.Register(() =>
{
    app.Services.GetRequiredService<INodeRepository>()
       .EnsureInitializedAsync(default).GetAwaiter().GetResult();
});

// Start the streaming coordinator before handling requests.
var coordinator = app.Services.GetRequiredService<EventStreamingCoordinator>();
CancellationTokenSource? tierMigrationCts = null;
Task? tierMigrationTask = null;

app.Lifetime.ApplicationStarted.Register(() =>
{
    coordinator.StartAsync(default).GetAwaiter().GetResult();
    if (streamRuntime.TierMigrationService is not null)
    {
        tierMigrationCts = new CancellationTokenSource();
        tierMigrationTask = streamRuntime.TierMigrationService.RunAsync(tierMigrationCts.Token);
    }
});
app.Lifetime.ApplicationStopping.Register(() =>
{
    if (tierMigrationTask is not null)
    {
        try
        {
            tierMigrationCts?.Cancel();
            tierMigrationTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            // Expected during shutdown.
        }
        finally
        {
            tierMigrationCts?.Dispose();
            tierMigrationCts = null;
            tierMigrationTask = null;
        }
    }

    coordinator.StopAsync(default).GetAwaiter().GetResult();
});
app.Lifetime.ApplicationStopped.Register(() =>
    streamRuntime.Node.DisposeAsync().AsTask().GetAwaiter().GetResult());

// ── Bootstrap admin DB schema on startup ─────────────────────────────────────
var scope = app.Services.CreateAsyncScope();
try
{
    var db = scope.ServiceProvider.GetRequiredService<IAdminDbContext>();
    await db.EnsureCreatedAsync().ConfigureAwait(false);
}
finally
{
    await scope.DisposeAsync().ConfigureAwait(false);
}

app.UseExceptionHandler();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapGet("/", () => "Beep Streaming Admin API — see /openapi in development.");

// ── Minimal API endpoint groups ───────────────────────────────────────────────
app.MapAllBeepEndpoints();
app.MapSetupEndpoints();
app.MapAdminAuthEndpoints();

// ── SignalR hub ───────────────────────────────────────────────────────────────
app.MapSignalRHubs();

app.MapDefaultEndpoints();

app.Run();

