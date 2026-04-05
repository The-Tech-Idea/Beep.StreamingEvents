using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Topics;

public sealed partial class TopicDetail
{
    [Parameter, EditorRequired]           public string                TopicName { get; set; } = string.Empty;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager     Nav         { get; set; } = default!;

    private TopicDetailDto? _topic;
    private Dictionary<string, string> _editableConfig = [];
    private bool _confirmDeleteVisible;
    private bool _isLoading;
    private bool _isSavingConfig;
    private string? _error;

    private List<BreadcrumbItem> _breadcrumbs =>
    [
        new("Home",   href: "/"),
        new("Topics", href: "/topics"),
        new(TopicName, href: null, disabled: true)
    ];

    protected override async Task OnParametersSetAsync()
    {
        if (!string.IsNullOrWhiteSpace(TopicName))
            await LoadTopicAsync();
    }

    private async Task LoadTopicAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetTopicDetailAsync(TopicName);
            if (!result.IsSuccess || result.Value is null)
            {
                _topic = null;
                _editableConfig = [];
                _error = result.ErrorMessage ?? $"Failed to load topic '{TopicName}'";
                return;
            }

            _topic = result.Value;
            _editableConfig = new Dictionary<string, string>(_topic.Config);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void UpdateConfigValue(string key, string value) => _editableConfig[key] = value;

    private async Task SaveConfig()
    {
        _isSavingConfig = true;
        _error = null;

        try
        {
            var result = await AdminClient.UpdateTopicConfigAsync(TopicName, new Dictionary<string, string>(_editableConfig));
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to update topic config";
                return;
            }

            await LoadTopicAsync();
        }
        finally
        {
            _isSavingConfig = false;
        }
    }

    private void ConfirmDelete()  => _confirmDeleteVisible = true;
    private void CancelDelete()   => _confirmDeleteVisible = false;

    private async Task ExecuteDelete()
    {
        _confirmDeleteVisible = false;

        var result = await AdminClient.DeleteTopicAsync(TopicName);
        if (result.IsSuccess)
        {
            Nav.NavigateTo("/topics");
            return;
        }

        _error = result.ErrorMessage ?? $"Failed to delete topic '{TopicName}'";
    }
}
