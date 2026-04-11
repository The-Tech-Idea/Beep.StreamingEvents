using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record IsrStatusDto(IReadOnlyList<TopicPartitionIsrDto> Partitions);
