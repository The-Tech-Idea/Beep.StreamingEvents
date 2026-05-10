namespace Beep.StreamingEvents.Web.Web.Services.Setup;

public interface ISetupStorageStepDomainService
{
    SetupStorageChoiceSummary BuildChoiceSummary(string provider);
    string GetProviderOptionClass(string currentProvider, string provider);
    string? NormalizeDbPath(string? dbPath);
}

public sealed class SetupStorageStepDomainService : ISetupStorageStepDomainService
{
    public SetupStorageChoiceSummary BuildChoiceSummary(string provider)
        => string.Equals(provider, "json", StringComparison.OrdinalIgnoreCase)
            ? new SetupStorageChoiceSummary(
                Title: "Best for development inspection",
                Description: "JSON files make it easy to inspect and tweak configuration manually while you are learning or demoing the service.",
                ContinueText: "Continue with JSON storage")
            : new SetupStorageChoiceSummary(
                Title: "Recommended starting point",
                Description: "SQLite is the easiest default for a single-instance beginner deployment. Switch later if you need a different storage strategy.",
                ContinueText: "Continue with SQLite storage");

    public string GetProviderOptionClass(string currentProvider, string provider)
    {
        var suffix = string.Equals(currentProvider, provider, StringComparison.OrdinalIgnoreCase) ? " is-active" : string.Empty;
        return $"beep-beginner-mode-option{suffix}";
    }

    public string? NormalizeDbPath(string? dbPath)
        => string.IsNullOrWhiteSpace(dbPath) ? null : dbPath.Trim();
}

public sealed record SetupStorageChoiceSummary(string Title, string Description, string ContinueText);