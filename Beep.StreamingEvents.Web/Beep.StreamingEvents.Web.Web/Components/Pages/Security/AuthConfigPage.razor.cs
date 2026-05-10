using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class AuthConfigPage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.SecurityAuth();

    private AuthConfigDto? _config;
    private string _scopesText = string.Empty;
    private bool _isLoading;
    private string? _error;
    private bool? _authTestResult;
    private string? _authTestError;

    protected override async Task OnInitializedAsync()
    {
        await LoadAuthConfigAsync().ConfigureAwait(false);
    }

    private async Task LoadAuthConfigAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetAuthConfigAsync().ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _config = null;
                _scopesText = string.Empty;
                _error = result.ErrorMessage ?? "Failed to load authentication configuration";
                return;
            }

            _config = new AuthConfigDto
            {
                Mode = result.Value.Mode,
                Authority = result.Value.Authority,
                ClientId = result.Value.ClientId,
                Scopes = [.. result.Value.Scopes],
                TokenExpiryMinutes = result.Value.TokenExpiryMinutes,
                Issuer = result.Value.Issuer,
                Audience = result.Value.Audience,
                Oidc = result.Value.Oidc
            };

            _scopesText = string.Join(' ', _config.Scopes);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task Save()
    {
        if (_config is null) return;

        _config.Scopes = _scopesText
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.UpdateAuthConfigAsync(_config).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to save authentication configuration";
                return;
            }

            Snackbar.Add("Auth configuration saved.", Severity.Success);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task TestConnection()
    {
        _isLoading = true;
        _error = null;
        _authTestResult = null;
        _authTestError = null;

        try
        {
            var result = await AdminClient.TestAuthConnectionAsync().ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _authTestResult = false;
                _authTestError = result.ErrorMessage ?? "Connection test failed.";
                return;
            }

            _authTestResult = result.Value;
            _authTestError = result.Value ? null : "Connection test failed.";
        }
        finally
        {
            _isLoading = false;
        }
    }

    private static bool ShowsAuthorityFields(string mode) =>
        mode is AuthMode.Jwt or AuthMode.OAuth2 or AuthMode.Oidc;

    private static bool ShowsClientFields(string mode) =>
        mode is AuthMode.OAuth2 or AuthMode.Oidc;

    private static bool UsesTokenExpiry(string mode) =>
        !string.Equals(mode, AuthMode.Disabled, StringComparison.OrdinalIgnoreCase);
}
