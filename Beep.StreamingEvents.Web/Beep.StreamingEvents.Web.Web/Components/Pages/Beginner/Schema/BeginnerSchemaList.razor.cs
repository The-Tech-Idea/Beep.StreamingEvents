using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.Schema;

public partial class BeginnerSchemaList : BeginnerClusterScopedComponentBase
{
    [Inject] private IBeginnerSchemasPageService PageService { get; set; } = default!;
    [Inject] private IBeginnerSchemasDomainService DomainService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private List<SchemaDto> _schemas = [];
    private bool _loading;
    private bool _loadFailed;
    private string? _error;
    private BeginnerSchemasViewState _viewState = new(
        LatestVersion: 0,
        SchemaStatus: "Loading",
        RecommendedStep: new BeginnerSchemasRecommendation(
            Label: "Loading",
            Title: "Checking your schemas",
            Description: "We are loading your schema summary now.",
            ActionText: "Back to beginner home",
            PrimaryRoute: NavConstants.BeginnerHome,
            OpenInAdvanced: false,
            Color: Color.Primary));

    private BeginnerSchemasViewState ViewState => _viewState;
    private BeginnerSchemasRecommendation RecommendedStep => _viewState.RecommendedStep;

    protected override async Task OnInitializedAsync()
        => await LoadSchemasAsync().ConfigureAwait(false);

    private async Task LoadSchemasAsync()
    {
        _loading = true;
        _error = null;
        _loadFailed = false;

        if (!HasClusterContext)
        {
            _loading = false;
            return;
        }

        try
        {
            _schemas = (await PageService.LoadSchemasAsync().ConfigureAwait(false)).ToList();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _loadFailed = true;
            _schemas = [];
        }
        finally
        {
            _viewState = DomainService.BuildViewState(_schemas, CurrentClusterId, _loadFailed);
            _loading = false;
        }
    }

    private async Task OpenRecommendedActionAsync()
    {
        if (RecommendedStep.OpenInAdvanced)
        {
            await OpenAdvancedAsync(RecommendedStep.PrimaryRoute).ConfigureAwait(false);
            return;
        }

        Nav.NavigateTo(RecommendedStep.PrimaryRoute);
    }

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }
}