using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.TopicsWorkspace;

public sealed partial class TopicServicesPage : ComponentBase
{
    private const int PageSize = 250;

    [Parameter] public string TopicName { get; set; } = string.Empty;
    [SupplyParameterFromQuery(Name = "cluster")] public string? ClusterId { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private List<BreadcrumbItem> _breadcrumbs = [];
    private TopicDetailDto? _topic;
    private bool _isLoading;
    private string? _error;
    private int _linkedConsumerCount;
    private int _matchingSchemaSubjectCount;
    private string TopicsOverviewRoute => Beep.StreamingEvents.Web.Web.Constants.NavConstants.TopicsWorkspaceForCluster(ClusterId);
    private string TopicsOverviewLabel => string.IsNullOrWhiteSpace(ClusterId) ? "All topics" : "Cluster topics";

    protected override async Task OnParametersSetAsync()
    {
        _breadcrumbs = BreadcrumbFactory.SelectedTopic(TopicName, ClusterId);

        if (!string.IsNullOrWhiteSpace(TopicName))
            await LoadTopicAsync().ConfigureAwait(false);
    }

    private async Task LoadTopicAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var topicTask = AdminClient.GetTopicDetailAsync(TopicName);
            var linkedConsumerCountTask = LoadLinkedConsumerCountAsync();
            var matchingSchemaSubjectCountTask = LoadMatchingSchemaSubjectCountAsync();

            await Task.WhenAll(topicTask, linkedConsumerCountTask, matchingSchemaSubjectCountTask).ConfigureAwait(false);

            var topicResult = await topicTask.ConfigureAwait(false);
            if (!topicResult.IsSuccess || topicResult.Value is null)
            {
                _topic = null;
                _error = topicResult.ErrorMessage ?? $"Failed to load topic '{TopicName}'";
            }
            else
            {
                _topic = topicResult.Value;
            }

            _linkedConsumerCount = await linkedConsumerCountTask.ConfigureAwait(false);
            _matchingSchemaSubjectCount = await matchingSchemaSubjectCountTask.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _topic = null;
            _linkedConsumerCount = 0;
            _matchingSchemaSubjectCount = 0;
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task<int> LoadLinkedConsumerCountAsync()
    {
        var groups = new List<ConsumerGroupSummaryDto>();
        var page = 1;

        while (true)
        {
            var result = await AdminClient.GetConsumerGroupsAsync(page, PageSize).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _error ??= result.ErrorMessage ?? $"Failed to load consumer groups for topic '{TopicName}'";
                return 0;
            }

            groups.AddRange(result.Value.Items);

            if (groups.Count >= result.Value.TotalCount || result.Value.Items.Count == 0)
                break;

            page++;
        }

        return groups.Count(group => group.Topics?.Any(topic => string.Equals(topic, TopicName, StringComparison.OrdinalIgnoreCase)) == true);
    }

    private async Task<int> LoadMatchingSchemaSubjectCountAsync()
    {
        var subjects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var page = 1;

        while (true)
        {
            var result = await AdminClient.GetSchemasAsync(page, PageSize).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _error ??= result.ErrorMessage ?? $"Failed to load schemas for topic '{TopicName}'";
                return 0;
            }

            foreach (var schema in result.Value.Items)
            {
                if (!string.IsNullOrWhiteSpace(schema.Subject) &&
                    schema.Subject.Contains(TopicName, StringComparison.OrdinalIgnoreCase))
                {
                    subjects.Add(schema.Subject);
                }
            }

            if (page * PageSize >= result.Value.TotalCount || result.Value.Items.Count == 0)
                break;

            page++;
        }

        return subjects.Count;
    }
}