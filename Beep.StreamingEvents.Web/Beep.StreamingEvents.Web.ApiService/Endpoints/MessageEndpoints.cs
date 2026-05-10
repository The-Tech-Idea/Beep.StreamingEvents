using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService.Endpoints;

public static class MessageEndpoints
{
    public static IEndpointRouteBuilder MapMessageEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiRouteConstants.Messages).WithTags("Messages");

        group.MapGet("/{topic}", async (
            string topic,
            IStreamingAdminService service,
            int? pageSize = null,
            int? maxMessages = null,
            long fromOffset = 0,
            DateTimeOffset? fromTimestamp = null,
            DateTimeOffset? toTimestamp = null,
            string? keyFilter = null,
            string? key = null,
            string? valueFilter = null,
            string? headerFilter = null,
            CancellationToken ct = default) =>
        {
            var filter = new MessageFilterViewModel
            {
                PageSize = pageSize ?? maxMessages ?? 50,
                FromOffset = fromOffset,
                FromTimestamp = fromTimestamp,
                ToTimestamp = toTimestamp,
                KeyFilter = keyFilter ?? key,
                ValueFilter = valueFilter,
                HeaderFilter = headerFilter,
            };
            var result = await service.GetMessagesAsync(topic, filter, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("GetMessages")
        .WithSummary("Browse messages in a topic");

        group.MapPost("", async (
            ProduceMessageViewModel vm, IStreamingAdminService service, CancellationToken ct) =>
        {
            var result = await service.ProduceMessageAsync(vm, ct).ConfigureAwait(false);
            return result.IsSuccess ? Results.Accepted() : Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
        })
        .WithName("ProduceMessage")
        .WithSummary("Produce a test message to a topic");

        return app;
    }
}
