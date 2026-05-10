using Beep.StreamingEvents.Web.Web.Services.Setup;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Setup;

public partial class WizardStep3 : ComponentBase
{
    [Inject] internal ISetupAuthModeStepDomainService DomainService { get; set; } = default!;
    [Inject] private ISetupAuthModeStepPageService PageService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private string _authMode = "local";
    private string _jwtSecret = string.Empty;
    private string _oidcAuthority = string.Empty;
    private string _oidcClientId = string.Empty;
    private string[] _errors = [];
    private bool _busy;
    private bool _showJwtSecret;

    private SetupAuthModeSummary ChoiceSummary => DomainService.BuildSummary(_authMode);

    protected override void OnInitialized()
    {
        var draft = PageService.LoadDraft();
        if (!draft.HasExistingDraft)
        {
            return;
        }

        _authMode = draft.AuthMode;
        _jwtSecret = draft.JwtSecret;
        _oidcAuthority = draft.OidcAuthority;
        _oidcClientId = draft.OidcClientId;
    }

    private async Task NextAsync()
    {
        _busy = true;
        _errors = [];

        try
        {
            var result = await PageService.SubmitAsync(_authMode, _jwtSecret, _oidcAuthority, _oidcClientId);
            if (result.Succeeded && !string.IsNullOrWhiteSpace(result.NextRoute))
            {
                Nav.NavigateTo(result.NextRoute);
                return;
            }

            _errors = result.Errors;
        }
        finally
        {
            _busy = false;
        }
    }

    private void ToggleJwtSecretVisibility()
        => _showJwtSecret = !_showJwtSecret;
}