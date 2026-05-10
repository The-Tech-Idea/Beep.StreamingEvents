using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Beginner;

public interface IBeginnerSchemasDomainService
{
    BeginnerSchemasViewState BuildViewState(IReadOnlyList<SchemaDto> schemas, string clusterId, bool loadFailed);
}

public sealed class BeginnerSchemasDomainService : IBeginnerSchemasDomainService
{
    public BeginnerSchemasViewState BuildViewState(IReadOnlyList<SchemaDto> schemas, string clusterId, bool loadFailed)
    {
        if (loadFailed)
        {
            return new BeginnerSchemasViewState(
                LatestVersion: 0,
                SchemaStatus: "Unknown",
                RecommendedStep: new BeginnerSchemasRecommendation(
                    Label: "Refresh first",
                    Title: "Reload your schema summary",
                    Description: "We could not load your schemas right now. Retry the page before using this summary as guidance.",
                    ActionText: "Retry schemas",
                    PrimaryRoute: NavConstants.BeginnerClusterSchemas(clusterId),
                    OpenInAdvanced: false,
                    Color: Color.Warning));
        }

        var latestVersion = schemas.Count == 0 ? 0 : schemas.Max(schema => schema.Version);

        if (schemas.Count == 0)
        {
            return new BeginnerSchemasViewState(
                LatestVersion: 0,
                SchemaStatus: "Optional",
                RecommendedStep: new BeginnerSchemasRecommendation(
                    Label: "Optional",
                    Title: "You can skip schemas for now",
                    Description: "If you are still learning the basic message flow, it is fine to continue without schemas and add them later.",
                    ActionText: "Back to cluster",
                    PrimaryRoute: NavConstants.BeginnerCluster(clusterId),
                    OpenInAdvanced: false,
                    Color: Color.Secondary));
        }

        return new BeginnerSchemasViewState(
            LatestVersion: latestVersion,
            SchemaStatus: "Active",
            RecommendedStep: new BeginnerSchemasRecommendation(
                Label: "Advanced later",
                Title: "Your schemas are already active",
                Description: "You already have schemas registered. Use the advanced registry when you need to inspect definitions or manage versions.",
                ActionText: "Open advanced registry",
                PrimaryRoute: NavConstants.Schemas,
                OpenInAdvanced: true,
                Color: Color.Info));
    }
}

public sealed record BeginnerSchemasViewState(
    int LatestVersion,
    string SchemaStatus,
    BeginnerSchemasRecommendation RecommendedStep);

public sealed record BeginnerSchemasRecommendation(
    string Label,
    string Title,
    string Description,
    string ActionText,
    string PrimaryRoute,
    bool OpenInAdvanced,
    Color Color);