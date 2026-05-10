using Beep.StreamingEvents.Web.Contracts.Services;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Encryption;

public sealed class EncryptionEffects(IStreamingAdminClient client)
{
    [EffectMethod]
    public async Task HandleLoadKeys(LoadEncryptionKeysAction _, IDispatcher dispatcher)
    {
        var result = await client.ListEncryptionKeysAsync().ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadEncryptionKeysSuccessAction(result.Value));
        else
            dispatcher.Dispatch(new LoadEncryptionKeysFailedAction(result.ErrorMessage ?? "Failed to load encryption keys"));
    }

    [EffectMethod]
    public async Task HandleGenerate(GenerateKeyAction action, IDispatcher dispatcher)
    {
        var result = await client.GenerateEncryptionKeyAsync(action.KeyId).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new GenerateKeySuccessAction());
            dispatcher.Dispatch(new LoadEncryptionKeysAction());
        }
        else
            dispatcher.Dispatch(new GenerateKeyFailedAction(result.ErrorMessage ?? "Failed to generate key"));
    }

    [EffectMethod]
    public async Task HandleRotate(RotateKeyAction action, IDispatcher dispatcher)
    {
        var result = await client.RotateEncryptionKeyAsync(action.KeyId).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new RotateKeySuccessAction());
            dispatcher.Dispatch(new LoadEncryptionKeysAction());
        }
        else
            dispatcher.Dispatch(new RotateKeyFailedAction(result.ErrorMessage ?? "Failed to rotate key"));
    }

    [EffectMethod]
    public async Task HandleDeleteKey(DeleteKeyAction action, IDispatcher dispatcher)
    {
        var result = await client.DeleteEncryptionKeyAsync(action.KeyId).ConfigureAwait(false);
        if (result.IsSuccess)
            dispatcher.Dispatch(new DeleteKeySuccessAction(action.KeyId));
        else
            dispatcher.Dispatch(new DeleteKeyFailedAction(result.ErrorMessage ?? "Failed to delete key"));
    }

    [EffectMethod]
    public async Task HandleLoadTopicConfig(LoadTopicEncryptionAction action, IDispatcher dispatcher)
    {
        var result = await client.GetTopicEncryptionConfigAsync(action.Topic).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
            dispatcher.Dispatch(new LoadTopicEncryptionSuccessAction(action.Topic, result.Value));
        else
            dispatcher.Dispatch(new LoadTopicEncryptionFailedAction(result.ErrorMessage ?? "Failed to load topic encryption config"));
    }

    [EffectMethod]
    public async Task HandleSetTopicConfig(SetTopicEncryptionAction action, IDispatcher dispatcher)
    {
        var result = await client.SetTopicEncryptionConfigAsync(action.Topic, action.Config).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            dispatcher.Dispatch(new SetTopicEncryptionSuccessAction());
            dispatcher.Dispatch(new LoadTopicEncryptionAction(action.Topic));
        }
        else
            dispatcher.Dispatch(new SetTopicEncryptionFailedAction(result.ErrorMessage ?? "Failed to set topic encryption config"));
    }
}
