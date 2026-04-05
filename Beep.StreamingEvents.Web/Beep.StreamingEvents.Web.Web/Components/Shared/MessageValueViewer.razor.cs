using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using System.Text.Json;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class MessageValueViewer : ComponentBase
{
    [Parameter] public string? Value    { get; set; }
    [Parameter] public string  Encoding { get; set; } = "utf8";

    [Inject] private IJSRuntime JS { get; set; } = default!;

    private bool   _isJson  = false;
    private bool   _rawMode = false;
    private bool   _copied  = false;
    private string _pretty  = string.Empty;

    protected override void OnParametersSet()
    {
        if (string.IsNullOrEmpty(Value))
        {
            _isJson = false;
            _pretty = string.Empty;
            return;
        }

        if (Encoding == "json" || LooksLikeJson(Value))
        {
            _isJson = true;
            _pretty = TryPrettyPrint(Value);
        }
        else
        {
            _isJson = false;
            _pretty = string.Empty;
        }
    }

    private async Task CopyAsync()
    {
        if (Value is null) return;
        await JS.InvokeVoidAsync("copyToClipboard", Value);
        _copied = true;
        await Task.Delay(1500);
        _copied = false;
        StateHasChanged();
    }

    private static bool LooksLikeJson(string s)
    {
        var trimmed = s.TrimStart();
        return trimmed.StartsWith('{') || trimmed.StartsWith('[');
    }

    private static string TryPrettyPrint(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch
        {
            return json;
        }
    }
}
