using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record MigrationVerificationDto(
    bool                  IsValid,
    int                   TopicsChecked,
    IReadOnlyList<string> MismatchedTopics,
    string?               ErrorMessage);
