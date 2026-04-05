using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

namespace Beep.StreamingEvents.Web.Web.Store.EventTail;

public sealed record PushEventTailEntryAction(EventTailEntryViewModel Entry);
public sealed record ClearEventTailAction;
public sealed record SetEventTailPausedAction(bool IsPaused);
