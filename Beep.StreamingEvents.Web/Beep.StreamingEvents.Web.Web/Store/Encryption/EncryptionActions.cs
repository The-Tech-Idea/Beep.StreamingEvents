using TheTechIdea.Beep.StreamandEvents.Security;

namespace Beep.StreamingEvents.Web.Web.Store.Encryption;

// ── Keys ──────────────────────────────────────────────────────────────────────
public sealed record LoadEncryptionKeysAction;
public sealed record LoadEncryptionKeysSuccessAction(IReadOnlyList<string> Keys);
public sealed record LoadEncryptionKeysFailedAction(string Error);

public sealed record GenerateKeyAction(string KeyId);
public sealed record GenerateKeySuccessAction;
public sealed record GenerateKeyFailedAction(string Error);

public sealed record RotateKeyAction(string KeyId);
public sealed record RotateKeySuccessAction;
public sealed record RotateKeyFailedAction(string Error);

public sealed record DeleteKeyAction(string KeyId);
public sealed record DeleteKeySuccessAction(string KeyId);
public sealed record DeleteKeyFailedAction(string Error);

// ── Topic Config ──────────────────────────────────────────────────────────────
public sealed record LoadTopicEncryptionAction(string Topic);
public sealed record LoadTopicEncryptionSuccessAction(string Topic, TopicEncryptionConfig Config);
public sealed record LoadTopicEncryptionFailedAction(string Error);

public sealed record SetTopicEncryptionAction(string Topic, TopicEncryptionConfig Config);
public sealed record SetTopicEncryptionSuccessAction;
public sealed record SetTopicEncryptionFailedAction(string Error);
