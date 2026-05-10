using Beep.StreamingEvents.Web.ApiService.Administration.Db;
using Beep.StreamingEvents.Web.ApiService.Administration.Models;
using Beep.StreamingEvents.Web.ApiService.Administration.Stores;
using Microsoft.Extensions.Options;

namespace Beep.StreamingEvents.Web.ApiService.Administration.Services;

// ── DTOs ─────────────────────────────────────────────────────────────────────

public sealed record WizardStep1Dto(
    string DbProvider,   // "sqlite" | "json"
    string? DbPath);

public sealed record WizardStep2Dto(
    string AdminEmail,
    string AdminDisplayName,
    string AdminPassword);

public sealed record WizardStep3Dto(
    string AuthMode,       // "local" | "oidc" | "apikey"
    string? JwtSecret,
    string? OidcAuthority,
    string? OidcClientId);

public sealed record WizardStep4Summary(
    bool   IsComplete,
    string DbProvider,
    string? DbPath,
    string AuthMode,
    string AdminEmail);

// ── Interface ─────────────────────────────────────────────────────────────────

public interface IAdminSetupService
{
    Task<bool> IsSetupCompleteAsync(CancellationToken ct = default);
    Task<WizardStep4Summary> GetSummaryAsync(CancellationToken ct = default);

    Task<string[]> ApplyStep1Async(WizardStep1Dto dto, CancellationToken ct = default);
    Task<string[]> ApplyStep2Async(WizardStep2Dto dto, CancellationToken ct = default);
    Task<string[]> ApplyStep3Async(WizardStep3Dto dto, CancellationToken ct = default);
    Task<string[]> FinalizeSetupAsync(CancellationToken ct = default);
}

// ── Implementation ────────────────────────────────────────────────────────────

public sealed class AdminSetupService : IAdminSetupService
{
    private readonly IAdminSetupStore   _setup;
    private readonly IAdminDbContext    _db;
    private readonly AdminPersistenceOptions _persistenceOptions;
    private readonly AdminPasswordHasher _hasher;
    private readonly ILogger<AdminSetupService> _log;

    public AdminSetupService(
        IAdminSetupStore setup,
        IAdminDbContext db,
        IOptions<AdminPersistenceOptions> persistenceOptions,
        AdminPasswordHasher hasher,
        ILogger<AdminSetupService> log)
    {
        _setup = setup;
        _db = db;
        _persistenceOptions = persistenceOptions.Value ?? new AdminPersistenceOptions();
        _hasher = hasher;
        _log = log;
    }

    public async Task<bool> IsSetupCompleteAsync(CancellationToken ct = default)
    {
        var state = await _setup.GetStateAsync(ct).ConfigureAwait(false);
        return state.IsComplete;
    }

    public async Task<WizardStep4Summary> GetSummaryAsync(CancellationToken ct = default)
    {
        var s = await _setup.GetStateAsync(ct).ConfigureAwait(false);
        var provider = AdminPersistenceOptions.NormalizeProvider(s.DbProvider);
        var path = string.IsNullOrWhiteSpace(s.DbPath)
            ? _persistenceOptions.GetDefaultPath(provider)
            : s.DbPath;
        return new WizardStep4Summary(s.IsComplete, provider, path, s.AuthMode, "");
    }

    // ── Step 1 — persistence provider ─────────────────────────────────────────

    public async Task<string[]> ApplyStep1Async(WizardStep1Dto dto, CancellationToken ct = default)
    {
        var errs = new List<string>();
        if (dto.DbProvider is not ("sqlite" or "json"))
            errs.Add("DbProvider must be 'sqlite' or 'json'.");

        if (errs.Count > 0) return [.. errs];

        var state = await _setup.GetStateAsync(ct).ConfigureAwait(false);
        state.DbProvider = AdminPersistenceOptions.NormalizeProvider(dto.DbProvider);
        state.DbPath = !string.IsNullOrWhiteSpace(dto.DbPath)
            ? dto.DbPath
            : _persistenceOptions.GetDefaultPath(state.DbProvider);

        await _setup.SaveStateAsync(state, ct).ConfigureAwait(false);
        _log.LogInformation("Setup step 1: provider={Provider}", state.DbProvider);
        return [];
    }

    // ── Step 2 — first admin account ──────────────────────────────────────────

    public async Task<string[]> ApplyStep2Async(WizardStep2Dto dto, CancellationToken ct = default)
    {
        var errs = new List<string>();
        if (string.IsNullOrWhiteSpace(dto.AdminEmail) || !dto.AdminEmail.Contains('@'))
            errs.Add("A valid email address is required.");
        if (string.IsNullOrWhiteSpace(dto.AdminDisplayName))
            errs.Add("Display name is required.");
        if (!AdminPasswordHasher.MeetsPolicy(dto.AdminPassword, out var pwErrs))
            errs.AddRange(pwErrs);

        if (errs.Count > 0) return [.. errs];

        // Prevent duplicate first-admin creation
        var existing = await _db.GetUserByEmailAsync(dto.AdminEmail, ct).ConfigureAwait(false);
        if (existing is null)
        {
            var admin = new Models.AdminUser
            {
                Id           = Guid.NewGuid().ToString(),
                Email        = dto.AdminEmail.Trim().ToLowerInvariant(),
                DisplayName  = dto.AdminDisplayName.Trim(),
                PasswordHash = "",
                Role         = AdminRoles.Admin,
                IsActive     = true,
                CreatedAt    = DateTime.UtcNow,
            };
            admin.PasswordHash = _hasher.Hash(admin, dto.AdminPassword);
            await _db.UpsertUserAsync(admin, ct).ConfigureAwait(false);
            _log.LogInformation("Setup step 2: admin user {Email} created", admin.Email);
        }

        return [];
    }

    // ── Step 3 — auth mode ────────────────────────────────────────────────────

    public async Task<string[]> ApplyStep3Async(WizardStep3Dto dto, CancellationToken ct = default)
    {
        var errs = new List<string>();
        if (dto.AuthMode is not (AdminAuthModes.Local or AdminAuthModes.Oidc or AdminAuthModes.ApiKey))
            errs.Add("AuthMode must be 'local', 'oidc', or 'apikey'.");

        if (dto.AuthMode == AdminAuthModes.Local && string.IsNullOrWhiteSpace(dto.JwtSecret))
            errs.Add("JwtSecret is required for local auth mode.");

        if (dto.AuthMode == AdminAuthModes.Oidc &&
            (string.IsNullOrWhiteSpace(dto.OidcAuthority) || string.IsNullOrWhiteSpace(dto.OidcClientId)))
            errs.Add("OidcAuthority and OidcClientId are required for OIDC auth mode.");

        if (errs.Count > 0) return [.. errs];

        var state = await _setup.GetStateAsync(ct).ConfigureAwait(false);
        state.AuthMode      = dto.AuthMode;
        state.JwtSecret     = dto.JwtSecret;
        state.OidcAuthority = dto.OidcAuthority;
        state.OidcClientId  = dto.OidcClientId;
        await _setup.SaveStateAsync(state, ct).ConfigureAwait(false);
        return [];
    }

    // ── Step 4 — finalize ─────────────────────────────────────────────────────

    public async Task<string[]> FinalizeSetupAsync(CancellationToken ct = default)
    {
        var state = await _setup.GetStateAsync(ct).ConfigureAwait(false);
        var users = await _db.ListUsersAsync(ct).ConfigureAwait(false);

        if (users.Count == 0)
            return ["At least one admin user must be created before finalizing setup."];

        if (string.IsNullOrWhiteSpace(state.AuthMode))
            return ["Auth mode must be configured before finalizing setup."];

        state.IsComplete  = true;
        state.CompletedAt = DateTime.UtcNow;
        await _setup.SaveStateAsync(state, ct).ConfigureAwait(false);
        _log.LogInformation("Setup finalized — auth mode: {AuthMode}", state.AuthMode);
        return [];
    }
}
