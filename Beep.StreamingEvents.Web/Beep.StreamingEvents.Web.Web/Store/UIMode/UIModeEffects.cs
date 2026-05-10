using Beep.StreamingEvents.Web.Web.Services.UX;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.UIMode;

public sealed class UIModeEffects
{
    private readonly IUIModeService _modeService;

    public UIModeEffects(IUIModeService modeService) => _modeService = modeService;

    [EffectMethod]
    public async Task HandleLoadModeAction(LoadModeAction action, IDispatcher dispatcher)
    {
        var mode = await _modeService.LoadModeAsync().ConfigureAwait(false);
        dispatcher.Dispatch(new LoadModeSuccessAction(mode));
    }

    [EffectMethod]
    public async Task HandleSetModeAction(SetModeAction action, IDispatcher dispatcher)
    {
        await _modeService.SetModeAsync(action.Mode).ConfigureAwait(false);
    }
}
