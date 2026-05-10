using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Beginner;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Beginner.MyConsumers;

public partial class MyConsumersList : BeginnerClusterScopedComponentBase
{
    [Inject] private IBeginnerConsumersPageService PageService { get; set; } = default!;
    [Inject] internal IBeginnerConsumersDomainService DomainService { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private List<ConsumerGroupSummaryDto> _consumers = [];
    private bool _loading;
    private bool _loadFailed;
    private string? _error;
    private BeginnerConsumersViewState _viewState = new(
        TotalMembers: 0,
        AttentionCount: 0,
        RecommendedStep: new BeginnerConsumersRecommendation(
            Label: "Loading",
            Title: "Checking your consumers",
            Description: "We are loading your consumer-group summary now.",
            ActionText: "Create consumer",
            PrimaryRoute: NavConstants.BeginnerCreateConsumer,
            OpenInAdvanced: false,
            Color: Color.Primary));

    private string CreateConsumerRoute => NavConstants.BeginnerClusterCreateConsumer(CurrentClusterId);
    private string SendMessageRoute => NavConstants.BeginnerClusterSendMessage(CurrentClusterId);

    private BeginnerConsumersViewState ViewState => _viewState;
    private BeginnerConsumersRecommendation RecommendedStep => _viewState.RecommendedStep;

    protected override async Task OnInitializedAsync()
        => await LoadConsumersAsync().ConfigureAwait(false);

    private async Task LoadConsumersAsync()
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
            _consumers = (await PageService.LoadConsumersAsync().ConfigureAwait(false)).ToList();
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _loadFailed = true;
            _consumers = [];
        }
        finally
        {
            _viewState = DomainService.BuildViewState(_consumers, CurrentClusterId, _loadFailed);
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