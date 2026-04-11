namespace Beep.StreamingEvents.Web.ApiService.Administration.Db;

public sealed class AdminPersistenceOptions
{
    public string Provider { get; set; } = "sqlite";
    public string SqlitePath { get; set; } = "./beep-admin/admin.db";
    public string? JsonPath { get; set; }
    public int AuditLogRetentionDays { get; set; } = 90;

    public string GetNormalizedProvider()
        => NormalizeProvider(Provider);

    public string GetDefaultPath(string? provider = null)
    {
        var normalizedProvider = NormalizeProvider(provider ?? Provider);
        if (normalizedProvider == "json")
        {
            return !string.IsNullOrWhiteSpace(JsonPath)
                ? JsonPath
                : Path.ChangeExtension(
                    !string.IsNullOrWhiteSpace(SqlitePath) ? SqlitePath : "./beep-admin/admin.db",
                    ".json");
        }

        return !string.IsNullOrWhiteSpace(SqlitePath)
            ? SqlitePath
            : "./beep-admin/admin.db";
    }

    public string ResolvePath(string? provider = null, string? configuredPath = null)
    {
        var path = !string.IsNullOrWhiteSpace(configuredPath)
            ? configuredPath
            : GetDefaultPath(provider);
        return Path.GetFullPath(path);
    }

    public static string NormalizeProvider(string? provider)
        => string.Equals(provider, "json", StringComparison.OrdinalIgnoreCase) ? "json" : "sqlite";
}