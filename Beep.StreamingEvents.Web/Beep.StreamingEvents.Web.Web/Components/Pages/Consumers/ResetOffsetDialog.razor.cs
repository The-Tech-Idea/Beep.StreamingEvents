using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Consumers;

public sealed partial class ResetOffsetDialog
{
    [Parameter] public string GroupId { get; set; } = string.Empty;
    [Parameter] public IReadOnlyList<string> Topics { get; set; } = [];
    [Parameter] public EventCallback OnClose { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private MudForm? _form;
    private bool _isValid;
    private bool _isResetting;
    private string? _error;
    private ResetOffsetViewModel _model = new();

    private void Cancel() => OnClose.InvokeAsync();

    private async Task Submit()
    {
        await _form!.Validate();
        if (!_isValid) return;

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
}
