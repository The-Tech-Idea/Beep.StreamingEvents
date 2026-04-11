using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record BackupInfoDto
{
    public string          BackupId    { get; init; } = string.Empty;
    public DateTimeOffset  Timestamp   { get; init; }
    public long            SizeBytes   { get; init; }
    public string          Status      { get; init; } = string.Empty;
    public string?         DownloadUrl { get; init; }
    public string?         Scope       { get; init; }
}
