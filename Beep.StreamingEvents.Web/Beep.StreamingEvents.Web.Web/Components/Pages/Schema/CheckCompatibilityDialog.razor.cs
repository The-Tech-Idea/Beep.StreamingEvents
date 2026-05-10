using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Schema;

public partial class CheckCompatibilityDialog : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    [Parameter] public SchemaDto Schema { get; set; } = default!;
    [Parameter] public EventCallback OnClose { get; set; }

    private string _candidateContent = string.Empty;
    private SchemaValidationResultDto? _result;
    private string? _error;
    private bool _busy;
    private bool _showDiff;

    private async Task RunCheck()
    {
        if (string.IsNullOrWhiteSpace(_candidateContent))
            return;

        _result = null;
        _error = null;
        _busy = true;

        var viewModel = new SchemaRegisterViewModel
        {
            Subject = Schema.Subject,
            Format = Schema.Format,
            SchemaDefinition = _candidateContent,
            Compatibility = Schema.Compatibility
        };

        try
        {
            var result = await AdminClient.ValidateSchemaAsync(viewModel).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _error = result.ErrorMessage ?? "Compatibility check failed.";
                return;
            }

            _result = result.Value;
        }
        finally
        {
            _busy = false;
        }
    }

    private static Color CompatColor(string compat) => compat.ToUpperInvariant() switch
    {
        "BACKWARD" => Color.Info,
        "FORWARD" => Color.Warning,
        "FULL" => Color.Success,
        _ => Color.Default
    };
}