using System;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Messaging;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using TheTechIdea.Beep.StreamandEvents.Admin.Schemas;
using TheTechIdea.Beep.StreamandEvents.Admin.Storage;
using TheTechIdea.Beep.StreamandEvents.Admin.Tenants;
using TheTechIdea.Beep.StreamandEvents.Security;
using TheTechIdea.Beep.StreamandEvents.Services;

namespace TheTechIdea.Beep.StreamandEvents.Admin;

/// <summary>
/// Core admin service — thin orchestration layer over EventStreamingCoordinator and
/// supporting stores.  Implemented as a sealed partial class, one file per domain area.
/// Each domain area that warranted dedicated seams (Storage, Messaging, Consumers,
/// Security, Schemas, Tenants) has an extracted internal service behind a focused
/// interface; remaining partials delegate directly to coordinator-level dependencies.
/// </summary>
/// <remarks>
/// <b>R3-P3-02 G3 — Root admin stability guard:</b> This file must contain ONLY the
/// constructor, required field declarations, and optional setter methods.  All domain
/// logic lives in the corresponding partial files.  Do not add new fields or logic here
/// — use a seam interface (AR1) or an optional setter delegating to a seam (AR3).
/// </remarks>
public sealed partial class StreamingAdminService : IStreamingAdminService
{
    // ── Domain seam services ──────────────────────────────────────────────
    private readonly IStreamingAdminStorageService  _storageService;
    private readonly IStreamingAdminMessageService  _messageService;
    private readonly IStreamingAdminConsumerService _consumerService;
    private readonly IStreamingAdminSchemaService   _schemaService;
    private readonly IStreamingAdminTenantService   _tenantService;
    private readonly IStreamingAdminSecurityService _securityService;

    // ── Direct coordinator / runtime dependencies ─────────────────────────
    private readonly IStreamRuntimeReadModel         _runtimeReadModel;
    private readonly IBrokerAdminClient              _brokerAdminClient;
    private readonly ISubscriptionAdminService  _subscriptionManagementService;
    private readonly ILogger<StreamingAdminService>  _logger;
    private readonly ISagaStateStore<object>         _sagaStore;
    private readonly IStreamStorageProvider          _storageProvider;
    private readonly IConsumerLagMonitor?            _lagMonitor;

    // ── Optional services (set after construction) ────────────────────────
    private Connectors.IConnectorManager?         _connectorManager;
    private IEncryptionProvider?                  _encryptionProvider;
    private Functions.IFunctionManager?            _functionManager;
    private INodeAdminManager?                    _nodeAdminManager;
    private IStreamWatchdog?                      _watchdog;
    private ReplicationManager?                   _replicationManager;

    public StreamingAdminService(
        IStreamingAdminStorageService    storageService,
        IStreamingAdminMessageService    messageService,
        IStreamingAdminConsumerService   consumerService,
        IStreamingAdminSchemaService     schemaService,
        IStreamingAdminTenantService     tenantService,
        IStreamingAdminSecurityService   securityService,
        IStreamRuntimeReadModel          runtimeReadModel,
        IBrokerAdminClient               brokerAdminClient,
        ISubscriptionAdminService   subscriptionManagementService,
        ILogger<StreamingAdminService>   logger,
        ISagaStateStore<object>          sagaStore,
        IStreamStorageProvider           storageProvider,
        IConsumerLagMonitor?             lagMonitor           = null,
        INodeAdminManager?               nodeAdminManager     = null,
        IBrokerAdapter?                  kvBroker             = null,
        IEventSerializer?                kvSerializer         = null,
        IPayloadStore?                   kvPayloadStore       = null,
        RetentionEnforcementService?     retentionService     = null,
        LagCalculatorService?            lagCalculatorSvc     = null,
        IStreamWatchdog?                 watchdog             = null,
        ITierMigrationService?           tierMigrationService = null)
    {
        ArgumentNullException.ThrowIfNull(storageService);
        ArgumentNullException.ThrowIfNull(messageService);
        ArgumentNullException.ThrowIfNull(consumerService);
        ArgumentNullException.ThrowIfNull(schemaService);
        ArgumentNullException.ThrowIfNull(tenantService);
        ArgumentNullException.ThrowIfNull(securityService);
        ArgumentNullException.ThrowIfNull(runtimeReadModel);
        ArgumentNullException.ThrowIfNull(brokerAdminClient);
        ArgumentNullException.ThrowIfNull(subscriptionManagementService);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(sagaStore);
        ArgumentNullException.ThrowIfNull(storageProvider);

        _storageService              = storageService;
        _messageService              = messageService;
        _consumerService             = consumerService;
        _schemaService               = schemaService;
        _tenantService               = tenantService;
        _securityService             = securityService;
        _runtimeReadModel            = runtimeReadModel;
        _brokerAdminClient           = brokerAdminClient;
        _subscriptionManagementService = subscriptionManagementService;
        _logger                      = logger;
        _sagaStore                   = sagaStore;
        _storageProvider             = storageProvider;
        _lagMonitor                  = lagMonitor;

        // ── Optional services (DI-injected; also overridable via Set* after construction) ──
        _nodeAdminManager = nodeAdminManager;
        _kvBroker         = kvBroker;
        _kvSerializer     = kvSerializer;
        _kvPayloadStore   = kvPayloadStore;
        _watchdog         = watchdog;
        if (retentionService     is not null) _storageService.SetRetentionService(retentionService);
        if (lagCalculatorSvc     is not null) _consumerService.SetLagCalculator(lagCalculatorSvc);
        if (tierMigrationService is not null) _storageService.SetTierMigrationService(tierMigrationService);
    }

    /// <summary>
    /// Sets the optional tiered-storage migration service for storage admin methods.
    /// Delegates to the storage domain seam.
    /// </summary>
    public void SetTierMigrationService(ITierMigrationService service)
        => _storageService.SetTierMigrationService(service);

    /// <summary>
    /// Sets the optional <see cref="Connectors.ConnectorManager"/> for connector admin methods.
    /// </summary>
    public void SetConnectorManager(Connectors.IConnectorManager manager) => _connectorManager = manager;

    /// <summary>
    /// Sets the optional <see cref="IEncryptionProvider"/> for encryption key management.
    /// </summary>
    public void SetEncryptionProvider(IEncryptionProvider provider) => _encryptionProvider = provider;

    /// <summary>
    /// Sets the optional <see cref="Functions.FunctionManager"/> for stream processing function admin methods.
    /// </summary>
    public void SetFunctionManager(Functions.IFunctionManager manager) => _functionManager = manager;

    /// <summary>
    /// Sets the optional <see cref="INodeAdminManager"/> for node lifecycle admin methods.
    /// </summary>
    public void SetNodeAdminManager(INodeAdminManager manager) => _nodeAdminManager = manager;

    /// <summary>
    /// Sets the optional retention enforcement service for storage admin methods.
    /// Delegates to the storage domain seam.
    /// </summary>
    public void SetRetentionService(RetentionEnforcementService service)
        => _storageService.SetRetentionService(service);

    /// <summary>
    /// Sets the optional <see cref="IStreamWatchdog"/> for node health snapshot access.
    /// </summary>
    public void SetWatchdog(IStreamWatchdog watchdog) => _watchdog = watchdog;

    /// <summary>
    /// Sets the optional <see cref="ReplicationManager"/> for ISR and replication lag queries.
    /// </summary>
    public void SetReplicationManager(ReplicationManager manager) => _replicationManager = manager;

    /// <summary>
    /// Sets the optional per-partition lag calculator service.
    /// Delegates to the consumer domain seam.
    /// </summary>
    public void SetLagCalculator(LagCalculatorService service)
        => _consumerService.SetLagCalculator(service);
}
