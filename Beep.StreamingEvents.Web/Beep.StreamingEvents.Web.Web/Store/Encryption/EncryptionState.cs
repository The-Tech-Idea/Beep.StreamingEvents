using TheTechIdea.Beep.StreamandEvents.Security;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Encryption;

[FeatureState]
public sealed record EncryptionState
{
    public bool                      IsLoading     { get; init; }
    public string?                   Error         { get; init; }
    public IReadOnlyList<string>?    Keys          { get; init; }
    public TopicEncryptionConfig?    TopicConfig   { get; init; }
    public string?                   SelectedTopic { get; init; }
}
