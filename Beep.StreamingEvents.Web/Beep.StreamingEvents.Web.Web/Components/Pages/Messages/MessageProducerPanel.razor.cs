using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Messages;

public sealed partial class MessageProducerPanel : ComponentBase
{
    [Parameter] public string TopicName { get; set; } = string.Empty;
    [Parameter] public EventCallback OnProduced { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private sealed class HeaderRow
    {
        public string Key { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
    }

    private ProduceMessageViewModel _model = new();
    private List<HeaderRow> _headerRows = [];
    private bool _isSending = false;
    private MessageProducerTemplateKind _selectedTemplate = MessageProducerTemplateKind.Json;
    private MessageProducerTemplateDefinition _template = MessageProducerTemplates.Create(MessageProducerTemplateKind.Json, string.Empty);

    private string PayloadLabel => _selectedTemplate == MessageProducerTemplateKind.Binary ? "Base64 payload" : "Value";

    protected override void OnInitialized()
        => ApplyTemplate(_selectedTemplate);

    protected override void OnParametersSet()
    {
        _model.Topic = TopicName;
        _template = MessageProducerTemplates.Create(_selectedTemplate, TopicName);
    }

    private void AddHeader() =>
        _headerRows.Add(new HeaderRow());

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
        _template = MessageProducerTemplates.Create(template, TopicName);
        _model = new ProduceMessageViewModel
        {
            Topic = TopicName,
            Key = key,
            PartitionId = partitionId,
            Value = _template.Value,
            ValueEncoding = _template.ValueEncoding,
        };
        _headerRows = _template.Headers
            .Select(header => new HeaderRow { Key = header.Key, Value = header.Value })
            .ToList();
    }

    private async Task SendAsync()
    {
        if (string.IsNullOrWhiteSpace(_model.Value))
        {
            Snackbar.Add("Value is required.", Severity.Warning);
            return;
        }

        if (_selectedTemplate == MessageProducerTemplateKind.Json && !MessageProducerTemplates.IsValidJson(_model.Value))
        {
            Snackbar.Add("JSON payload is invalid.", Severity.Warning);
            return;
        }

        if (_selectedTemplate == MessageProducerTemplateKind.Binary && !MessageProducerTemplates.IsValidBase64(_model.Value))
        {
            Snackbar.Add("Binary payloads must be valid base64.", Severity.Warning);
            return;
        }

        try
        {
            _isSending = true;
            _model.Headers = _headerRows
                .Where(row => !string.IsNullOrWhiteSpace(row.Key))
                .ToDictionary(row => row.Key.Trim(), row => row.Value);

            var result = await AdminClient.ProduceMessageAsync(_model);
            if (!result.IsSuccess)
            {
                Snackbar.Add($"Failed: {result.ErrorMessage ?? "Unknown error"}", Severity.Error);
                return;
            }

            Snackbar.Add("Message sent.", Severity.Success);
            ApplyTemplate(_selectedTemplate);

            if (OnProduced.HasDelegate)
                await OnProduced.InvokeAsync();
        }
        finally
        {
            _isSending = false;
        }
    }
}
