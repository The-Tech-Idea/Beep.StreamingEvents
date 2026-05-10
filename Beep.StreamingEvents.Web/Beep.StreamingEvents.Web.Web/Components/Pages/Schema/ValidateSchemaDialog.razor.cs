using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Schema;

public sealed partial class ValidateSchemaDialog : ComponentBase
{
    [Parameter] public SchemaDto Schema { get; set; } = default!;
    [Parameter] public EventCallback OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private string _samplePayload = string.Empty;
    private SchemaValidationResultDto? _result;
    private string? _error;
    private bool _busy;

    private async Task RunValidation()
    {
        if (string.IsNullOrWhiteSpace(_samplePayload)) return;

        _result = null;
        _error = null;
        _busy = true;

        var vm = new SchemaRegisterViewModel
        {
            Subject       = Schema.Subject,
            Format        = Schema.Format,
            SchemaDefinition       = _samplePayload,
            Compatibility = Schema.Compatibility
        };

        try
        {
            var result = await AdminClient.ValidateSchemaAsync(vm).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _error = result.ErrorMessage ?? "Validation failed.";
                return;
            }

            _result = result.Value;
        }
        finally
        {
            _busy = false;
        }
    }
}
