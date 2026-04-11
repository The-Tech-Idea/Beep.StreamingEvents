using System;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Validates that a required string property is not null or whitespace.
/// Emits a <see cref="ConfigSeverity.Warning"/> when the field is absent.
/// </summary>
public sealed class RequiredFieldRule : IConfigRule
{
    private readonly string _field;
    private readonly Func<object, string> _extractor;

    public RequiredFieldRule(string field, Func<object, string> extractor)
    {
        _field     = field     ?? throw new ArgumentNullException(nameof(field));
        _extractor = extractor ?? throw new ArgumentNullException(nameof(extractor));
    }

    public ConfigDiagnostic Evaluate(object target)
    {
        var value = _extractor(target);
        return string.IsNullOrWhiteSpace(value)
            ? new ConfigDiagnostic(ConfigSeverity.Warning, _field,
                $"'{_field}' is not set; a random value will be generated.",
                $"Set '{_field}' explicitly.")
            : null;
    }
}
