using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TierOverviewDto(
    TierMigrationStatusDto            Status,
    IReadOnlyList<TopicTierSummaryDto> TopicSummaries);
