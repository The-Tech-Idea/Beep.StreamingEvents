using Beep.StreamingEvents.Web.Web.Services.Setup;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Setup;

public partial class WizardStep2 : ComponentBase
{
    [Inject] private ISetupAdminAccountStepPageService PageService { get; set; } = default!;
    [Inject] private ISetupAdminAccountStepDomainService DomainService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private string _email = string.Empty;
    private string _displayName = string.Empty;
    private string _password = string.Empty;
    private string[] _errors = [];
    private bool _busy;
    private bool _showPassword;
    private MudForm? _form;

    private SetupAdminAccountSummary AccountSummary => DomainService.BuildSummary(_email, _displayName);

    protected override void OnInitialized()
    {
        var draft = PageService.LoadDraft();
        if (!draft.HasExistingDraft)
        {
            return;
        }

        _email = draft.Email;
        _displayName = draft.DisplayName;
    }

    private async Task NextAsync()
    {
        if (_form is not null)
        {
            await _form.ValidateAsync();
            if (!_form.IsValid)
            {
                return;
            }
        }

        _busy = true;
        _errors = [];

        try
        {
            var result = await PageService.SubmitAsync(_email, _displayName, _password);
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

    private void TogglePasswordVisibility()
        => _showPassword = !_showPassword;
}