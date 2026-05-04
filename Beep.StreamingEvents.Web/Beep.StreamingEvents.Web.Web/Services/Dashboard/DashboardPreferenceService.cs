using Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;
using Microsoft.JSInterop;
using System.Text.Json;

namespace Beep.StreamingEvents.Web.Web.Services.Dashboard;

/// <summary>
/// Owns widget-preference state and localStorage persistence for the Overview dashboard.
/// All widget manipulation methods delegate pure computation to <see cref="OverviewPageHelpers"/>.
/// </summary>
public interface IDashboardPreferenceService
{
    IReadOnlyList<OverviewWidgetPreference> Preferences { get; }
    string? DraggedWidgetId { get; }
    string? DropTargetWidgetId { get; }
    int VisibleWidgetCount { get; }
    IReadOnlyList<OverviewWidgetPreference> OrderedVisibleWidgets { get; }

    bool IsWidgetVisible(string widgetId);
    bool CanToggleWidgetVisibility(string widgetId);
    bool CanShiftWidget(string widgetId, int direction);

    Task LoadAsync(CancellationToken ct = default);
    Task ShiftWidgetAsync(string widgetId, int direction);
    Task ToggleWidgetVisibilityAsync(string widgetId);
    Task ResetLayoutAsync();

    void BeginDrag(string widgetId);
    void SetDropTarget(string widgetId);
    Task HandleDropAsync(string targetWidgetId);
    void ClearDrag();
}

public sealed class DashboardPreferenceService : IDashboardPreferenceService
{
    private readonly IJSRuntime _js;

    private IReadOnlyList<OverviewWidgetPreference> _preferences =
        OverviewPageHelpers.DefaultWidgetPreferences.ToArray();
    private string? _draggedWidgetId;
    private string? _dropTargetWidgetId;

    public DashboardPreferenceService(IJSRuntime js) => _js = js;

    public IReadOnlyList<OverviewWidgetPreference> Preferences => _preferences;
    public string? DraggedWidgetId => _draggedWidgetId;
    public string? DropTargetWidgetId => _dropTargetWidgetId;

    public int VisibleWidgetCount => _preferences.Count(w => w.IsVisible);
    public IReadOnlyList<OverviewWidgetPreference> OrderedVisibleWidgets =>
        _preferences.Where(w => w.IsVisible).ToArray();

    public bool IsWidgetVisible(string widgetId)
        => _preferences.FirstOrDefault(w =>
               string.Equals(w.Id, widgetId, StringComparison.OrdinalIgnoreCase))?.IsVisible
           ?? OverviewPageHelpers.GetWidgetDefinition(widgetId).IsVisibleByDefault;

    public bool CanToggleWidgetVisibility(string widgetId)
        => !IsWidgetVisible(widgetId) || VisibleWidgetCount > 1;

    public bool CanShiftWidget(string widgetId, int direction)
    {
        var index = FindIndex(widgetId);
        if (index < 0) return false;
        var target = index + direction;
        return target >= 0 && target < _preferences.Count;
    }

    public async Task LoadAsync(CancellationToken ct = default)
    {
        try
        {
            var stored = await _js.InvokeAsync<string?>(
                "localStorage.getItem", OverviewPageHelpers.WidgetStorageKey);

            if (string.IsNullOrWhiteSpace(stored))
            {
                _preferences = OverviewPageHelpers.DefaultWidgetPreferences.ToArray();
                return;
            }

            var saved = JsonSerializer.Deserialize<List<OverviewWidgetPreference>>(stored);
            _preferences = OverviewPageHelpers.NormalizeWidgetPreferences(saved);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or JSException)
        {
            _preferences = OverviewPageHelpers.DefaultWidgetPreferences.ToArray();
        }
    }

    public async Task ShiftWidgetAsync(string widgetId, int direction)
    {
        _preferences = OverviewPageHelpers.ShiftWidget(_preferences, widgetId, direction);
        await PersistAsync();
    }

    public async Task ToggleWidgetVisibilityAsync(string widgetId)
    {
        if (!CanToggleWidgetVisibility(widgetId)) return;
        _preferences = OverviewPageHelpers.SetWidgetVisibility(
            _preferences, widgetId, !IsWidgetVisible(widgetId));
        await PersistAsync();
    }

    public async Task ResetLayoutAsync()
    {
        _preferences = OverviewPageHelpers.DefaultWidgetPreferences.ToArray();
        await PersistAsync();
    }

    public void BeginDrag(string widgetId)
    {
        _draggedWidgetId = widgetId;
        _dropTargetWidgetId = null;
    }

    public void SetDropTarget(string widgetId)
    {
        if (!string.IsNullOrWhiteSpace(_draggedWidgetId)
            && !string.Equals(_draggedWidgetId, widgetId, StringComparison.Ordinal))
        {
            _dropTargetWidgetId = widgetId;
        }
    }

    public async Task HandleDropAsync(string targetWidgetId)
    {
        if (string.IsNullOrWhiteSpace(_draggedWidgetId)
            || string.Equals(_draggedWidgetId, targetWidgetId, StringComparison.Ordinal))
        {
            ClearDrag();
            return;
        }

        _preferences = OverviewPageHelpers.MoveWidget(_preferences, _draggedWidgetId, targetWidgetId);
        await PersistAsync();
        ClearDrag();
    }

    public void ClearDrag()
    {
        _draggedWidgetId = null;
        _dropTargetWidgetId = null;
    }

    private int FindIndex(string widgetId)
    {
        for (var i = 0; i < _preferences.Count; i++)
            if (string.Equals(_preferences[i].Id, widgetId, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    private async Task PersistAsync()
    {
        try
        {
            var payload = JsonSerializer.Serialize(_preferences);
            await _js.InvokeVoidAsync(
                "localStorage.setItem", OverviewPageHelpers.WidgetStorageKey, payload);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSDisconnectedException or JSException)
        {
        }
    }
}
