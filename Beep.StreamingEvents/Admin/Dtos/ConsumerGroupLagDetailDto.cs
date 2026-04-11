using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ConsumerGroupLagDetailDto(
    string                         GroupId,
    long                           TotalLag,
    IReadOnlyList<PartitionLagDto> Partitions);
