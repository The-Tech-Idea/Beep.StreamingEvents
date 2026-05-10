using Beep.StreamingEvents.Web.Web.Services.Auth;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Auth;

public partial class LoginPage : ComponentBase
{
    [Inject] private IAdminAccessPageService AccessPageService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private string _email = string.Empty;
    private string _password = string.Empty;
    private string? _error;
    private bool _busy;
    private bool _showPassword;
    private MudForm? _form;

    protected override async Task OnInitializedAsync()
    {
        var redirectRoute = await AccessPageService.EnsureLoginEntryAsync();
        if (!string.IsNullOrWhiteSpace(redirectRoute))
        {
            Nav.NavigateTo(redirectRoute);
        }
    }

    private async Task LoginAsync()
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
        _error = null;

        try
        {
            var result = await AccessPageService.LoginAsync(_email, _password);
            if (result.Succeeded && !string.IsNullOrWhiteSpace(result.RedirectRoute))
            {
                Nav.NavigateTo(result.RedirectRoute);
                return;
            }

            _error = result.ErrorMessage;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task HandleKeyDown(KeyboardEventArgs e)
    {
        if (e.Key == "Enter")
        {
            await LoginAsync();
        }
    }

    private void TogglePasswordVisibility()
        => _showPassword = !_showPassword;
}