using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.MyStreams;

public partial class MyTopicsList : BeginnerClusterScopedComponentBase
{
    [Inject] private IBeginnerTopicsPageService PageService { get; set; } = default!;
    [Inject] internal IBeginnerTopicsDomainService DomainService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private List<TopicSummaryDto> _topics = [];
    private bool _loading;
    private bool _loadFailed;
    private string? _error;
    private string? _search;
    private BeginnerTopicsViewState _viewState = new(
        TotalPartitions: 0,
        RecommendedMetricValue: "Loading",
        RecommendedStep: new BeginnerTopicsRecommendation(
            Label: "Loading",
            Title: "Checking your topics",
            Description: "We are loading your topic workspace summary now.",
            ActionText: "Create topic",
            PrimaryRoute: NavConstants.BeginnerCreateTopic,
            SecondaryRoute: NavConstants.BeginnerSendMessage,
            Color: MudBlazor.Color.Primary));

            private string CreateTopicRoute => NavConstants.BeginnerClusterCreateTopic(CurrentClusterId);
            private string SendMessageRoute => NavConstants.BeginnerClusterSendMessage(CurrentClusterId);
            private string CreateConsumerRoute => NavConstants.BeginnerClusterCreateConsumer(CurrentClusterId);
            private string GuidedTourRoute => NavConstants.BeginnerClusterGettingStarted(CurrentClusterId);

    private BeginnerTopicsViewState ViewState => _viewState;
    private BeginnerTopicsRecommendation RecommendedStep => _viewState.RecommendedStep;

    protected override async Task OnInitializedAsync()
        => await LoadTopicsAsync().ConfigureAwait(false);

    private async Task LoadTopicsAsync()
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
            _topics = (await PageService.LoadTopicsAsync(_search).ConfigureAwait(false)).ToList();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _loadFailed = true;
            _topics = [];
        }
        finally
        {
            _viewState = DomainService.BuildViewState(_topics, CurrentClusterId, _loadFailed);
            _loading = false;
        }
    }

    private async Task OnSearchChanged(string? value)
    {
        _search = value;
        await LoadTopicsAsync().ConfigureAwait(false);
    }

    private void OpenRecommendedAction()
        => Nav.NavigateTo(RecommendedStep.PrimaryRoute);

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }
}