using Beep.StreamingEvents.Web.Contracts.Admin;
using Beep.StreamingEvents.Web.Web.Services.Setup;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Setup;

public partial class WizardStep4 : ComponentBase
{
    [Inject] private ISetupReviewStepPageService PageService { get; set; } = default!;
    [Inject] private ISetupReviewStepDomainService DomainService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private SetupSummaryResponse? _summary;
    private string[] _errors = [];
    private bool _busy;

    private string DbPathLabel => DomainService.GetDbPathLabel(_summary);
    private string AdminEmailLabel => DomainService.GetAdminEmailLabel(_summary);
    private string AuthModeLabel => DomainService.GetAuthModeLabel(_summary);
    private string AuthModeDescription => DomainService.GetAuthModeDescription(_summary);

    protected override async Task OnInitializedAsync()
        => _summary = await PageService.LoadSummaryAsync().ConfigureAwait(false);

    private async Task FinalizeAsync()
    {
        _busy = true;
        _errors = [];

        try
        {
            var result = await PageService.FinalizeAsync().ConfigureAwait(false);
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
}