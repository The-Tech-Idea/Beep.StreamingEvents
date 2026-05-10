using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Functions;

public interface IFunctionCatalogDomainService
{
    IReadOnlyList<FunctionSummaryDto> FilterFunctions(IReadOnlyList<FunctionSummaryDto> items, string searchText, string statusFilter);
    IReadOnlyList<string> GetAvailableStatuses(IReadOnlyList<FunctionSummaryDto> items);
    int GetRunningFunctionCount(IReadOnlyList<FunctionSummaryDto> items);
    long GetProcessedCount(IReadOnlyList<FunctionSummaryDto> items);
    long GetErrorCount(IReadOnlyList<FunctionSummaryDto> items);
    string GetEmptyStateMessage(int totalCount);
    string GetShowingSummary(int filteredCount, int totalCount);
}

public sealed class FunctionCatalogDomainService : IFunctionCatalogDomainService
{
    public IReadOnlyList<FunctionSummaryDto> FilterFunctions(IReadOnlyList<FunctionSummaryDto> items, string searchText, string statusFilter)
        => items.Where(item => MatchesFilters(item, searchText, statusFilter)).ToList();

    public IReadOnlyList<string> GetAvailableStatuses(IReadOnlyList<FunctionSummaryDto> items)
        => items
            .Select(item => item.Status)
            .Where(status => !string.IsNullOrWhiteSpace(status))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(status => status, StringComparer.OrdinalIgnoreCase)
            .ToList()!;

    public int GetRunningFunctionCount(IReadOnlyList<FunctionSummaryDto> items)
        => items.Count(item => string.Equals(item.Status, "Running", StringComparison.OrdinalIgnoreCase));

    public long GetProcessedCount(IReadOnlyList<FunctionSummaryDto> items)
        => items.Sum(item => item.MessagesProcessed);

    public long GetErrorCount(IReadOnlyList<FunctionSummaryDto> items)
        => items.Sum(item => item.ErrorCount);

    public string GetEmptyStateMessage(int totalCount)
        => totalCount == 0
            ? "No functions deployed."
            : "No functions match the current filters.";

    public string GetShowingSummary(int filteredCount, int totalCount)
        => $"Showing {filteredCount} of {totalCount} function(s). Exports use the filtered result set.";

    private static bool MatchesFilters(FunctionSummaryDto item, string searchText, string statusFilter)
    {
        if (!string.IsNullOrWhiteSpace(statusFilter)
            && !string.Equals(item.Status, statusFilter, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(searchText))
            return true;

        return Contains(item.Name, searchText)
            || Contains(item.Type, searchText)
            || Contains(item.InputTopic, searchText)
            || Contains(item.OutputTopic, searchText)
            || Contains(item.Status, searchText);
    }

    private static bool Contains(string? value, string searchText)
        => !string.IsNullOrWhiteSpace(value)
            && value.Contains(searchText, StringComparison.OrdinalIgnoreCase);
}