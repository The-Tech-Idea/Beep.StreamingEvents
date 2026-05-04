namespace Beep.StreamingEvents.Web.Web.Services.PageServices;

/// <summary>
/// Encapsulates the loading-state, error, and items pattern shared by every list page.
/// </summary>
public interface IListPageService<TItem>
{
    bool IsLoading { get; }
    string? Error { get; }
    IReadOnlyList<TItem> Items { get; }

    Task LoadAsync(CancellationToken ct = default);
    Task RefreshAsync(CancellationToken ct = default);

    /// <summary>Raised whenever IsLoading, Error, or Items changes so pages can call StateHasChanged.</summary>
    event Action? StateChanged;
}
