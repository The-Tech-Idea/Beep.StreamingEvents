using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Messages;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Wizards.Messages;

public partial class SendMessageWizard : BeginnerClusterScopedComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IMessageProducerDomainService ProducerDomainService { get; set; } = default!;

    private readonly List<string> _steps = ["Select Topic", "Compose Message", "Send & Confirm"];
    private readonly HashSet<int> _completedSteps = [];

    private int _currentStep;
    private string? _error;
    private bool _loadingTopics;
    private List<TopicSummaryDto> _topics = [];
    private string _selectedTopic = string.Empty;
    private string _key = string.Empty;
    private string _value = string.Empty;

    private string TopicsRoute => NavConstants.BeginnerClusterMyTopics(CurrentClusterId);
    private string CreateTopicRoute => NavConstants.BeginnerClusterCreateTopic(CurrentClusterId);

    private bool _isValid => _currentStep switch
    {
        0 => !string.IsNullOrWhiteSpace(_selectedTopic),
        1 => !string.IsNullOrWhiteSpace(_value),
        2 => true,
        _ => false
    };

    protected override async Task OnInitializedAsync()
    {
        if (!HasClusterContext)
        {
            return;
        }

        _loadingTopics = true;

        try
        {
            var result = await AdminClient.GetTopicsAsync(page: 1, pageSize: 100).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                _topics = result.Value.Items.ToList();
        }
        catch
        {
        }
        finally
        {
            _loadingTopics = false;
        }
    }

    private Task OnStepChanged(int newStep)
    {
        if (newStep > _currentStep)
            _completedSteps.Add(_currentStep);

        _currentStep = newStep;
        _error = null;
        return Task.CompletedTask;
    }

    private async Task OnSend()
    {
        _error = null;

        try
        {
            var template = ProducerDomainService.IsJson(_value)
                ? MessageProducerTemplateKind.Json
                : MessageProducerTemplateKind.Text;

            var validationError = ProducerDomainService.ValidatePayload(template, _value);
            if (validationError is not null)
            {
                _error = validationError;
                return;
            }

            var request = ProducerDomainService.BuildRequest(_selectedTopic, _key, _value, template);
            var result = await AdminClient.ProduceMessageAsync(request).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                Snackbar.Add("Message sent successfully!", Severity.Success);
                Nav.NavigateTo(TopicsRoute);
            }
            else
            {
                _error = result.ErrorMessage ?? "Failed to send message";
            }
        }
        catch (Exception ex)
        {
            _error = $"Error: {ex.Message}";
        }
    }

    private void OnCancel() => Nav.NavigateTo(ClusterWorkspaceRoute);

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }

    private void FormatJson()
    {
        if (ProducerDomainService.TryFormatJson(_value, out var formatted))
            _value = formatted;
    }

    private bool IsValidJson(string value) => ProducerDomainService.IsJson(value);
}