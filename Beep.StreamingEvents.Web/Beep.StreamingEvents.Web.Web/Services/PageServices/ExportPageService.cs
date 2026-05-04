using Beep.StreamingEvents.Web.Web.Components.Shared;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Services.PageServices;

public interface IExportPageService
{
    bool IsExporting { get; }

    /// <summary>
    /// Serializes <paramref name="items"/> and triggers a browser file-download.
    /// Sets <see cref="IsExporting"/> while in-flight so callers can disable their UI.
    /// </summary>
    Task ExportAsync<T>(
        string baseName,
        string extension,
        string contentType,
        IReadOnlyList<T> items,
        Func<IReadOnlyList<T>, string> serialize,
        string successMessage,
        Func<Task>? onStateChanged = null);
}

public sealed class ExportPageService : IExportPageService
{
    private readonly IJSRuntime _js;
    private readonly ISnackbar  _snackbar;

    public bool IsExporting { get; private set; }

    public ExportPageService(IJSRuntime js, ISnackbar snackbar)
    {
        _js       = js;
        _snackbar = snackbar;
    }

    public async Task ExportAsync<T>(
        string baseName,
        string extension,
        string contentType,
        IReadOnlyList<T> items,
        Func<IReadOnlyList<T>, string> serialize,
        string successMessage,
        Func<Task>? onStateChanged = null)
    {
        if (IsExporting)
            return;

        IsExporting = true;
        if (onStateChanged is not null)
            await onStateChanged().ConfigureAwait(false);

        try
        {
            var content  = serialize(items);
            var fileName = TableExportHelpers.BuildFileName(baseName, extension);

            await _js.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType)
                     .ConfigureAwait(false);

            _snackbar.Add(successMessage, Severity.Success);
        }
        catch (InvalidOperationException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            _snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            IsExporting = false;
            if (onStateChanged is not null)
                await onStateChanged().ConfigureAwait(false);
        }
    }
}
