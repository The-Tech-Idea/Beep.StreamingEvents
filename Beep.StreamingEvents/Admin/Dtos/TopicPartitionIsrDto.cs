using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record TopicPartitionIsrDto(
    string                  Topic,
    int                     Partition,
    long                    HighWatermark,
    IReadOnlyList<string>   InSyncReplicas,
    IReadOnlyList<ReplicaLagDto> ReplicaLags);
