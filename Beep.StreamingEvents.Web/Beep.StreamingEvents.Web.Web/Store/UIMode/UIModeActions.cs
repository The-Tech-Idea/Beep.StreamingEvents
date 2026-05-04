namespace Beep.StreamingEvents.Web.Web.Store.UIMode;

public sealed record LoadModeAction;
public sealed record LoadModeSuccessAction(Services.UX.UIMode Mode);
public sealed record SetModeAction(Services.UX.UIMode Mode);
