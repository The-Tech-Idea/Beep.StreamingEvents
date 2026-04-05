using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Topics;

public sealed partial class CreateTopicDialog
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    /// <summary>Called when the dialog should close (success or cancel).</summary>
    [Parameter, EditorRequired] public EventCallback OnClose { get; set; }

    private MudForm?            _form;
    private TopicCreateViewModel Model { get; set; } = new();
    private bool _isSubmitting;
    private string? _error;
    private bool IsSubmitting => _isSubmitting;

    // Parallel lists to back the dynamic config rows
    private List<string> _configKeys   = [];
    private List<string> _configValues = [];

    private void AddConfigRow()
    {
        _configKeys.Add(string.Empty);
        _configValues.Add(string.Empty);
    }

    private void RemoveConfigRow(int idx)
    {
        _configKeys.RemoveAt(idx);
        _configValues.RemoveAt(idx);
    }

    private void UpdateConfigKey(int idx, string value)   => _configKeys[idx]   = value;
    private void UpdateConfigValue(int idx, string value) => _configValues[idx] = value;

    private static string? ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Topic name is required.";
        if (name.Contains(' '))              return "Topic name must not contain spaces.";
        return null;
    }

    private async Task Submit()
    {
        if (_form is null) return;
        await _form.Validate();
        if (!_form.IsValid) return;

        // Merge dynamic config rows into the model
        Model.Config.Clear();
        for (var i = 0; i < _configKeys.Count; i++)
        {
            var key = _configKeys[i].Trim();
            if (!string.IsNullOrEmpty(key))
                Model.Config[key] = _configValues[i];
        }

        _isSubmitting = true;
        _error = null;

        try
        {
            var result = await AdminClient.CreateTopicAsync(Model);
            if (result.IsSuccess)
            {
                await OnClose.InvokeAsync();
                return;
            }

            _error = result.ErrorMessage ?? "Failed to create topic";
        }
        finally
        {
            _isSubmitting = false;
        }
    }

    private async Task Cancel() => await OnClose.InvokeAsync();
}
