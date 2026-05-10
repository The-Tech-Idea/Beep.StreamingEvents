using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class MessageValueViewer : ComponentBase
{
    [Parameter] public string? Value    { get; set; }
    [Parameter] public string  Encoding { get; set; } = "utf8";

    [Inject] private IJSRuntime JS { get; set; } = default!;

    private bool         _isJson = false;
    private bool         _rawMode = false;
    private bool         _copied = false;
    private MarkupString _highlighted = new(string.Empty);

    protected override void OnParametersSet()
    {
        var display = MessageValueFormatter.Format(Value, Encoding);
        _isJson = display.IsJson;
        _highlighted = display.HighlightedMarkup;
    }

    private async Task CopyAsync()
    {
        if (Value is null) return;
        await JS.InvokeVoidAsync("copyToClipboard", Value).ConfigureAwait(false);
        _copied = true;
        await Task.Delay(1500).ConfigureAwait(false);
        _copied = false;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);
    }
}
