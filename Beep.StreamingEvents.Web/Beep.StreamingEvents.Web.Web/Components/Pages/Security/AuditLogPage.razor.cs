using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Security;
using Beep.StreamingEvents.Web.Contracts.Services;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Security;

public sealed partial class AuditLogPage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private const int PageSize = 50;

    private readonly AuditLogFilter _filter = new();
    private IReadOnlyList<AuditLogEntryDto> _auditLog = [];
    private int _auditLogTotalCount;
    private int _auditPage = 1;
    private bool _isLoading;
    private string? _error;

    private int TotalPages => Math.Max(1,
        (int)Math.Ceiling(_auditLogTotalCount / (double)PageSize));

    protected override async Task OnInitializedAsync()
    {
        await LoadPage(1);
    }

    private async Task LoadPage(int page)
    {
        _isLoading = true;
        _error = null;

        try
        {
            var logsTask = AdminClient.GetAuditLogsAsync(_filter, page, PageSize);
            var countTask = AdminClient.GetAuditLogTotalCountAsync(_filter);

            await Task.WhenAll(logsTask, countTask);

            var logsResult = await logsTask;
            if (!logsResult.IsSuccess || logsResult.Value is null)
            {
                _auditLog = [];
                _error = logsResult.ErrorMessage ?? "Failed to load audit log";
                return;
            }

            var countResult = await countTask;
            if (countResult.IsSuccess)
                _auditLogTotalCount = countResult.Value;

            _auditLog = logsResult.Value;
            _auditPage = page;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task ApplyFilter() => await LoadPage(1);

    private Task ReloadCurrentPageAsync() => LoadPage(_auditPage);

    private async Task ResetFilter()
    {
        _filter.Principal = null;
        _filter.Action = null;
        _filter.Result = null;
        _filter.From = null;
        _filter.To = null;
        await LoadPage(1);
    }

    private async Task PrevPage()
    {
        if (_auditPage > 1)
            await LoadPage(_auditPage - 1);
    }

    private async Task NextPage()
    {
        if (_auditPage < TotalPages)
            await LoadPage(_auditPage + 1);
    }

    private static MudBlazor.Color ResultColor(string result) => result switch
    {
        "Success" => MudBlazor.Color.Success,
        "Denied" => MudBlazor.Color.Error,
        "Error" => MudBlazor.Color.Warning,
        _ => MudBlazor.Color.Default,
    };
}
