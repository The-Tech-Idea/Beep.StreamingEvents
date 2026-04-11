using System;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record ReplicaLagDto(
    string   FollowerId,
    long     LeaderOffset,
    long     FollowerOffset,
    long     LagMessages,
    TimeSpan LagTime,
    bool     InSync);
