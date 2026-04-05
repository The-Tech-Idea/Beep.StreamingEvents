using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Store.Messages;
using Fluxor;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Messages;

public sealed partial class MessageProducerPanel : ComponentBase
{
    [Parameter] public string TopicName { get; set; } = string.Empty;

    [Inject] private IDispatcher    Dispatcher    { get; set; } = default!;
    [Inject] private ISnackbar      Snackbar      { get; set; } = default!;
    [Inject] private IState<MessagesState> MessagesState { get; set; } = default!;

    private sealed class HeaderRow { public string Key { get; set; } = string.Empty; public string Value { get; set; } = string.Empty; }

    private ProduceMessageViewModel _model     = new();
    private List<HeaderRow>         _headerRows = [];
    private bool                    _isSending  = false;

    protected override void OnParametersSet() =>
        _model.Topic = TopicName;

    private void AddHeader() =>
        _headerRows.Add(new HeaderRow());

    private void RemoveHeader(int index) =>
        _headerRows.RemoveAt(index);

    private async Task SendAsync()
    {
        if (string.IsNullOrWhiteSpace(_model.Value))
        {
            Snackbar.Add("Value is required.", Severity.Warning);
            return;
        }

        _isSending = true;
        _model.Headers = _headerRows
            .Where(r => !string.IsNullOrWhiteSpace(r.Key))
            .ToDictionary(r => r.Key, r => r.Value);

        Dispatcher.Dispatch(new ProduceMessageAction(_model));

        // Brief wait so the state can update; a real app would subscribe to ProduceMessageSuccessAction
        await Task.Delay(200);

        if (MessagesState.Value.Error is { } error)
        {
            Snackbar.Add($"Failed: {error}", Severity.Error);
        }
        else
        {
            Snackbar.Add("Message sent.", Severity.Success);
            _model      = new ProduceMessageViewModel { Topic = TopicName };
            _headerRows = [];
        }

        _isSending = false;
    }
}
