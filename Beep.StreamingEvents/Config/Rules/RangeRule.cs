using System;

namespace TheTechIdea.Beep.StreamandEvents.Config;

/// <summary>
/// Validates that a numeric property value falls within an inclusive <c>[min, max]</c> range.
/// Emits a <see cref="ConfigSeverity.Error"/> when the value is out of range.
/// Null values are treated as optional (no diagnostic emitted).
/// </summary>
public sealed class RangeRule : IConfigRule
{
    private readonly string _field;
    private readonly Func<object, double?> _extractor;
    private readonly double _min;
    private readonly double _max;

    public RangeRule(string field, Func<object, double?> extractor, double min, double max)
    {
        _field     = field     ?? throw new ArgumentNullException(nameof(field));
        _extractor = extractor ?? throw new ArgumentNullException(nameof(extractor));
        _min       = min;
        _max       = max;
    }

    public ConfigDiagnostic Evaluate(object target)
    {
        var value = _extractor(target);
        if (value == null) return null;
        return value < _min || value > _max
            ? new ConfigDiagnostic(ConfigSeverity.Error, _field,
                $"'{_field}' value {value} is out of range [{_min}..{_max}].",
                $"Set '{_field}' between {_min} and {_max}.")
            : null;
    }
}
