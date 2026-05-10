using Beep.StreamingEvents.Web.Web.Services.Setup;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Setup;

public partial class WizardStep1 : ComponentBase
{
    [Inject] private ISetupStorageStepPageService PageService { get; set; } = default!;
    [Inject] internal ISetupStorageStepDomainService DomainService { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private string _provider = "sqlite";
    private string _dbPath = string.Empty;
    private string[] _errors = [];
    private bool _busy;

    private SetupStorageChoiceSummary ChoiceSummary => DomainService.BuildChoiceSummary(_provider);

    protected override void OnInitialized()
    {
        var draft = PageService.LoadDraft();
        if (!draft.HasExistingDraft)
        {
            return;
        }

        _provider = draft.Provider;
        _dbPath = draft.DbPath;
    }

    private async Task NextAsync()
    {
        _busy = true;
        _errors = [];

        try
        {
            var result = await PageService.SubmitAsync(_provider, _dbPath);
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