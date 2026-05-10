using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Schema;

public sealed partial class RegisterSchemaDialog : ComponentBase
{
    /// <summary>Pre-fills the subject when registering a new version from SchemaDetail.</summary>
    [Parameter] public string? Subject { get; set; }
    [Parameter] public EventCallback<bool> OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private SchemaRegisterViewModel _model = new();
    private SchemaValidationResultDto? _validationResult;
    private string _errorMsg = string.Empty;
    private bool _busy;

    protected override void OnParametersSet()
    {
        if (!string.IsNullOrEmpty(Subject))
            _model.Subject = Subject;

        if (string.IsNullOrWhiteSpace(_model.Format))
            _model.Format = "Json";

        if (string.IsNullOrWhiteSpace(_model.Compatibility))
            _model.Compatibility = "Backward";
    }

    private async Task ValidateSyntax()
    {
        if (string.IsNullOrWhiteSpace(_model.SchemaDefinition))
        {
            _errorMsg = "Schema content is required before validating.";
            return;
        }

        _errorMsg = string.Empty;
        _busy = true;

        try
        {
            var result = await AdminClient.ValidateSchemaAsync(_model).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _validationResult = null;
                _errorMsg = result.ErrorMessage ?? "Schema validation failed.";
                return;
            }

            _validationResult = result.Value;
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task Submit()
    {
        if (string.IsNullOrWhiteSpace(_model.Subject))
        {
            _errorMsg = "Subject is required.";
            return;
        }

        if (string.IsNullOrWhiteSpace(_model.SchemaDefinition))
        {
            _errorMsg = "Schema content is required.";
            return;
        }

        _errorMsg = string.Empty;
        _busy = true;

        try
        {
            var result = await AdminClient.RegisterSchemaAsync(_model).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _errorMsg = result.ErrorMessage ?? "Failed to register schema";
                return;
            }

            await OnClose.InvokeAsync(true).ConfigureAwait(false);
        }
        finally
        {
            _busy = false;
        }
    }
}
