using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class GenerateApiKeyDialog
{
    [Parameter] public EventCallback<bool> OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private MudForm _form = default!;
    private bool _isValid;
    private bool _isSaving;
    private string? _error;
    private string? _generatedKey;

    private readonly GenerateApiKeyModel _model = new();

    private static readonly string[] _availableScopes = ["read", "write", "admin", "schema", "metrics"];

    private void ToggleScope(string scope, bool add)
    {
        if (add && !_model.Scopes.Contains(scope))
            _model.Scopes.Add(scope);
        else if (!add)
            _model.Scopes.Remove(scope);
    }

    private async Task Submit()
    {
        await _form.ValidateAsync().ConfigureAwait(false);
        if (!_isValid) return;

        _isSaving = true;

        try
        {
            _error = null;
            var result = await AdminClient.GenerateApiKeyAsync(_model).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _error = result.ErrorMessage ?? "Failed to generate API key";
                return;
            }

            _generatedKey = result.Value.PlainKey;
        }
        finally
        {
            _isSaving = false;
        }
    }

    private async Task CopyKey()
    {
        if (_generatedKey is null) return;
        await JS.InvokeVoidAsync("navigator.clipboard.writeText", _generatedKey).ConfigureAwait(false);
        Snackbar.Add("Key copied to clipboard.", Severity.Info);
    }

    private Task Done() => OnClose.InvokeAsync(true);

    private Task Cancel() => OnClose.InvokeAsync(false);
}
