using System;
using System.Net.Http;
using System.Net.Http.Json;
using Beep.StreamingEvents.Web.Contracts.Constants;
using TheTechIdea.Beep.StreamandEvents.Services.Facades;

namespace Beep.StreamingEvents.Web.Contracts.Runtime;

public sealed class NodeRuntimeProfileHttpClient
{
    private readonly HttpClient _http;

    public NodeRuntimeProfileHttpClient(HttpClient http) => _http = http;

    public Task<NodeRuntimeProfileActionResponse> GetProfileAsync(string? configPath = null, CancellationToken ct = default)
        => SendAsync<object>(HttpMethod.Get, BuildProfilePath(configPath), body: null, ct);

    public Task<NodeRuntimeProfileActionResponse> SaveProfileAsync(NodeRuntimeProfileApplyRequest request, CancellationToken ct = default)
        => SendAsync(HttpMethod.Post, $"/{ApiRouteConstants.NodeConfig}", request, ct);

    public Task<NodeRuntimeProfileActionResponse> SwitchStorageProviderAsync(NodeRuntimeProfileStorageSwitchRequest request, CancellationToken ct = default)
        => SendAsync(HttpMethod.Post, $"/{ApiRouteConstants.NodeConfig}/storage/switch", request, ct);

    private async Task<NodeRuntimeProfileActionResponse> SendAsync<TBody>(
        HttpMethod method,
        string url,
        TBody? body,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body);

        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var payload = await response.Content.ReadFromJsonAsync<NodeRuntimeProfileActionResponse>(cancellationToken: ct).ConfigureAwait(false);
        if (payload is not null)
            return payload;

        return new NodeRuntimeProfileActionResponse(
            response.IsSuccessStatusCode,
            false,
            response.IsSuccessStatusCode
                ? "Runtime profile request completed."
                : "Runtime profile request failed.",
            response.IsSuccessStatusCode ? null : $"{(int)response.StatusCode} {response.ReasonPhrase}",
            response.IsSuccessStatusCode ? "None" : "Unexpected",
            Array.Empty<string>(),
            Array.Empty<OperatorValidationIssue>(),
            null);
    }

    private static string BuildProfilePath(string? configPath)
    {
        var path = $"/{ApiRouteConstants.NodeConfig}";
        if (string.IsNullOrWhiteSpace(configPath))
            return path;

        return $"{path}?configPath={Uri.EscapeDataString(configPath.Trim())}";
    }
}

public sealed record NodeRuntimeProfileApplyRequest(
    string NodeId,
    string? DisplayName,
    string Role,
    string StorageProvider,
    string? StorageConnectionOrDataDir,
    bool ClusterEnabled,
    IReadOnlyList<string>? ClusterSeeds,
    int ReplicationFactor,
    bool HttpEnabled,
    int HttpPort,
    bool HealthEnabled,
    string OutputPath,
    bool DryRun = false);

public sealed record NodeRuntimeProfileStorageSwitchRequest(
    string Provider,
    string? Connection = null,
    bool Hot = false,
    string? ConfigPath = null);

public sealed record NodeRuntimeProfileActionResponse(
    bool IsSuccess,
    bool IsNoOp,
    string Summary,
    string? Detail,
    string ErrorCategory,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<OperatorValidationIssue> ValidationIssues,
    NodeRuntimeProfileSnapshot? Profile);