using Beep.StreamingEvents.Web.Web.Store.Query;
using Fluxor;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.BeepQL;

public partial class QueryConsolePage
{
    [Inject] private IState<QueryState> State { get; set; } = default!;
    [Inject] private IDispatcher Dispatcher { get; set; } = default!;

    private string _ql = string.Empty;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Dispatcher.Dispatch(new LoadContinuousQueriesAction());
    }

    private void Execute() => Dispatcher.Dispatch(new ExecuteQueryAction(_ql));
    private void Explain() => Dispatcher.Dispatch(new ExplainQueryAction(_ql));
    private void RefreshCQ() => Dispatcher.Dispatch(new LoadContinuousQueriesAction());
    private void DropCQ(string id) => Dispatcher.Dispatch(new DropContinuousQueryAction(id));
}
