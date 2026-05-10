using Microsoft.JSInterop;

namespace Beep.StreamingEvents.Web.Web.Services.UX;

public enum UIMode { Beginner, Advanced }

public interface IUIModeService
{
    UIMode CurrentMode { get; }
    event EventHandler<UIMode>? ModeChanged;
    Task SetModeAsync(UIMode mode, CancellationToken ct = default);
    Task<UIMode> LoadModeAsync(CancellationToken ct = default);
}

public sealed class UIModeService : IUIModeService
{
    private readonly IJSRuntime _js;
    private UIMode _currentMode = UIMode.Beginner;

    public UIMode CurrentMode => _currentMode;
    public event EventHandler<UIMode>? ModeChanged;

    public UIModeService(IJSRuntime js) => _js = js;

    public async Task SetModeAsync(UIMode mode, CancellationToken ct = default)
    {
        _currentMode = mode;
        var modeString = mode.ToString().ToLowerInvariant();
        await _js.InvokeVoidAsync("localStorage.setItem", "beep-ui-mode", modeString).ConfigureAwait(false);
        ModeChanged?.Invoke(this, mode);
    }

    public async Task<UIMode> LoadModeAsync(CancellationToken ct = default)
    {
        var modeString = await _js.InvokeAsync<string?>("localStorage.getItem", "beep-ui-mode").ConfigureAwait(false);
        _currentMode = Enum.TryParse<UIMode>(modeString, true, out var mode) ? mode : UIMode.Beginner;
        return _currentMode;
    }
}
