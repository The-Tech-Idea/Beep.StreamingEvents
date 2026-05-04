using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Consumers;

public sealed partial class ResetOffsetDialog
{
    [Parameter] public string GroupId { get; set; } = string.Empty;
    [Parameter] public IReadOnlyList<string> Topics { get; set; } = [];
    [Parameter] public IReadOnlyList<PartitionLagDto> PartitionLags { get; set; } = [];
    [Parameter] public EventCallback OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm? _form;
    private bool _isValid;
    private bool _isResetting;
    private string? _error;
    private ResetOffsetViewModel _model = new();
    private ConsumerOffsetResetPreviewResult _preview = new();

    private bool CanSubmit => !_isResetting && _isValid && _preview.CanApply;

    protected override void OnParametersSet()
    {
        if ((string.IsNullOrWhiteSpace(_model.Topic) || !Topics.Contains(_model.Topic, StringComparer.OrdinalIgnoreCase)) && Topics.Count > 0)
            _model.Topic = Topics[0];

        UpdatePreview();
    }

    private void Cancel() => OnClose.InvokeAsync();

    private Task OnTopicChanged(string? value)
    {
        _model.Topic = value ?? string.Empty;
        UpdatePreview();
        return Task.CompletedTask;
    }

    private Task OnTargetChanged(string? value)
    {
        _model.Target = value ?? nameof(OffsetResetTarget.Earliest);
        if (!string.Equals(_model.Target, nameof(OffsetResetTarget.SpecificOffset), StringComparison.OrdinalIgnoreCase))
            _model.Offset = null;

        UpdatePreview();
        return Task.CompletedTask;
    }

    private Task OnOffsetChanged(long? value)
    {
        _model.Offset = value;
        UpdatePreview();
        return Task.CompletedTask;
    }

    private async Task Submit()
    {
        await _form!.ValidateAsync();
        UpdatePreview();
        if (!CanSubmit) return;

        _model.GroupId = GroupId;
        _isResetting = true;
        _error = null;

        try
        {
            var result = await AdminClient.ResetOffsetAsync(GroupId, _model);
            if (result.IsSuccess)
            {
                await OnClose.InvokeAsync();
                return;
            }

            _error = result.ErrorMessage ?? $"Failed to reset offsets for '{GroupId}'";
        }
        finally
        {
            _isResetting = false;
        }
    }

    private void UpdatePreview()
        => _preview = ConsumerGroupPageHelpers.BuildResetPreview(PartitionLags, _model);
}
