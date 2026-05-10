using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Messages;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Messages;

public sealed partial class MessageProducerPanel : ComponentBase
{
    [Parameter] public string TopicName { get; set; } = string.Empty;
    [Parameter] public EventCallback OnProduced { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IMessageProducerDomainService ProducerDomainService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private ProduceMessageViewModel _model = new();
    private List<MessageHeaderDraft> _headerRows = [];
    private bool _isSending = false;
    private MessageProducerTemplateKind _selectedTemplate = MessageProducerTemplateKind.Json;
    private MessageProducerTemplateDefinition _template = default!;

    private string PayloadLabel => ProducerDomainService.GetPayloadLabel(_selectedTemplate);

    protected override void OnInitialized()
        => ApplyTemplate(_selectedTemplate);

    protected override void OnParametersSet()
    {
        _model.Topic = TopicName;
        _template = ProducerDomainService.CreateTemplate(_selectedTemplate, TopicName);
    }

    private void AddHeader() =>
        _headerRows.Add(new MessageHeaderDraft());

    private void RemoveHeader(int index) =>
        _headerRows.RemoveAt(index);

    private void OnTemplateChanged(MessageProducerTemplateKind template)
    {
        _selectedTemplate = template;
        ApplyTemplate(template);
    }

    private void ApplyTemplate(MessageProducerTemplateKind template)
    {
        var key = _model.Key;
        var partitionId = _model.PartitionId;
        _template = ProducerDomainService.CreateTemplate(template, TopicName);
        _model = ProducerDomainService.CreateDraft(template, TopicName, key, partitionId);
        _headerRows = ProducerDomainService.CreateHeaderDrafts(_template).ToList();
    }

    private async Task SendAsync()
    {
        var validationError = ProducerDomainService.ValidatePayload(_selectedTemplate, _model.Value);
        if (validationError is not null)
        {
            Snackbar.Add(validationError, Severity.Warning);
            return;
        }

        try
        {
            _isSending = true;
            var request = ProducerDomainService.BuildRequest(TopicName, _model.Key, _model.Value, _selectedTemplate, _model.PartitionId, _headerRows);
            var result = await AdminClient.ProduceMessageAsync(request).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                Snackbar.Add($"Failed: {result.ErrorMessage ?? "Unknown error"}", Severity.Error);
                return;
            }

            Snackbar.Add("Message sent.", Severity.Success);
            ApplyTemplate(_selectedTemplate);

            if (OnProduced.HasDelegate)
                await OnProduced.InvokeAsync().ConfigureAwait(false);
        }
        finally
        {
            _isSending = false;
        }
    }
}
