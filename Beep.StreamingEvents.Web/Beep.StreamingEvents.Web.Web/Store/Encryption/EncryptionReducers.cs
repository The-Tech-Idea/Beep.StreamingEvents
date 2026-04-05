using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Encryption;

public static class EncryptionReducers
{
    // ── Keys ─────────────────────────────────────────────────────────────────
    [ReducerMethod(typeof(LoadEncryptionKeysAction))]
    public static EncryptionState OnLoadKeys(EncryptionState state) =>
        state with { IsLoading = true, Error = null };

    [ReducerMethod]
    public static EncryptionState OnLoadKeysSuccess(EncryptionState state, LoadEncryptionKeysSuccessAction action) =>
        state with { IsLoading = false, Keys = action.Keys };

    [ReducerMethod]
    public static EncryptionState OnLoadKeysFailed(EncryptionState state, LoadEncryptionKeysFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static EncryptionState OnDeleteKeySuccess(EncryptionState state, DeleteKeySuccessAction action) =>
        state with { Keys = state.Keys?.Where(k => k != action.KeyId).ToList() };

    [ReducerMethod]
    public static EncryptionState OnDeleteKeyFailed(EncryptionState state, DeleteKeyFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static EncryptionState OnGenerateKeyFailed(EncryptionState state, GenerateKeyFailedAction action) =>
        state with { Error = action.Error };

    [ReducerMethod]
    public static EncryptionState OnRotateKeyFailed(EncryptionState state, RotateKeyFailedAction action) =>
        state with { Error = action.Error };

    // ── Topic Config ─────────────────────────────────────────────────────────
    [ReducerMethod]
    public static EncryptionState OnLoadTopicEnc(EncryptionState state, LoadTopicEncryptionAction action) =>
        state with { IsLoading = true, Error = null, SelectedTopic = action.Topic };

    [ReducerMethod]
    public static EncryptionState OnLoadTopicEncSuccess(EncryptionState state, LoadTopicEncryptionSuccessAction action) =>
        state with { IsLoading = false, TopicConfig = action.Config, SelectedTopic = action.Topic };

    [ReducerMethod]
    public static EncryptionState OnLoadTopicEncFailed(EncryptionState state, LoadTopicEncryptionFailedAction action) =>
        state with { IsLoading = false, Error = action.Error };

    [ReducerMethod]
    public static EncryptionState OnSetTopicEncFailed(EncryptionState state, SetTopicEncryptionFailedAction action) =>
        state with { Error = action.Error };
}
