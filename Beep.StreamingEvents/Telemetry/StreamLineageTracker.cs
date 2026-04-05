using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Telemetry;

// ═══════════════════════════════════════════════════════════════════════════════
//  Stream Lineage Tracker — builds a DAG of data flow:
//    producer → topic → function → topic → consumer → sink
//  Each component registers its inputs/outputs; the graph is queryable.
// ═══════════════════════════════════════════════════════════════════════════════

/// <summary>Kind of node in the lineage graph.</summary>
public enum LineageNodeKind { Topic, Producer, Consumer, Function, Connector, Sink, MaterializedView }

/// <summary>A node in the data-flow graph.</summary>
public sealed record LineageNode(
    string Id,
    string Name,
    LineageNodeKind Kind,
    Dictionary<string, string> Metadata = null)
{
    public Dictionary<string, string> Metadata { get; init; } = Metadata ?? new();
}

/// <summary>A directed edge (data flows from <see cref="SourceId"/> → <see cref="TargetId"/>).</summary>
public sealed record LineageEdge(string SourceId, string TargetId, string Label = null);

/// <summary>Full lineage graph snapshot.</summary>
public sealed record LineageGraph(
    IReadOnlyList<LineageNode> Nodes,
    IReadOnlyList<LineageEdge> Edges);

/// <summary>
/// Tracks the full data-flow lineage for all registered components.
/// Thread-safe; components call <see cref="RegisterNodeAsync"/> and
/// <see cref="RegisterEdgeAsync"/> during startup or reconfiguration.
/// </summary>
public sealed class StreamLineageTracker
{
    private readonly ConcurrentDictionary<string, LineageNode> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentBag<LineageEdge> _edges = new();
    private readonly SemaphoreSlim _lock = new(1, 1);

    // ═════════════════════════════════════════════════════════════════════
    //  Registration
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Register a component in the lineage graph.</summary>
    public Task RegisterNodeAsync(string id, string name, LineageNodeKind kind,
        Dictionary<string, string> metadata = null, CancellationToken ct = default)
    {
        _nodes[id] = new LineageNode(id, name, kind, metadata);
        return Task.CompletedTask;
    }

    /// <summary>Register a data-flow edge (source → target).</summary>
    public Task RegisterEdgeAsync(string sourceId, string targetId, string label = null,
        CancellationToken ct = default)
    {
        _edges.Add(new LineageEdge(sourceId, targetId, label));
        return Task.CompletedTask;
    }

    /// <summary>Convenience: register a function with its input and output topics.</summary>
    public async Task RegisterFunctionAsync(
        string functionId, string functionName,
        IEnumerable<string> inputTopics, IEnumerable<string> outputTopics,
        CancellationToken ct = default)
    {
        await RegisterNodeAsync(functionId, functionName, LineageNodeKind.Function, ct: ct)
            .ConfigureAwait(false);

        foreach (var t in inputTopics)
        {
            var topicId = $"topic:{t}";
            await RegisterNodeAsync(topicId, t, LineageNodeKind.Topic, ct: ct).ConfigureAwait(false);
            await RegisterEdgeAsync(topicId, functionId, "input", ct).ConfigureAwait(false);
        }
        foreach (var t in outputTopics)
        {
            var topicId = $"topic:{t}";
            await RegisterNodeAsync(topicId, t, LineageNodeKind.Topic, ct: ct).ConfigureAwait(false);
            await RegisterEdgeAsync(functionId, topicId, "output", ct).ConfigureAwait(false);
        }
    }

    /// <summary>Convenience: register a connector that reads from source and writes to a topic.</summary>
    public async Task RegisterConnectorAsync(
        string connectorId, string connectorName,
        string sourceName, string targetTopic,
        CancellationToken ct = default)
    {
        await RegisterNodeAsync(connectorId, connectorName, LineageNodeKind.Connector, ct: ct)
            .ConfigureAwait(false);
        await RegisterNodeAsync($"source:{sourceName}", sourceName, LineageNodeKind.Sink, ct: ct)
            .ConfigureAwait(false);
        var topicId = $"topic:{targetTopic}";
        await RegisterNodeAsync(topicId, targetTopic, LineageNodeKind.Topic, ct: ct)
            .ConfigureAwait(false);

        await RegisterEdgeAsync($"source:{sourceName}", connectorId, "ingest", ct).ConfigureAwait(false);
        await RegisterEdgeAsync(connectorId, topicId, "produce", ct).ConfigureAwait(false);
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Querying
    // ═════════════════════════════════════════════════════════════════════

    /// <summary>Return the full lineage graph.</summary>
    public Task<LineageGraph> GetLineageGraphAsync(CancellationToken ct = default)
    {
        var nodes = _nodes.Values.ToList();
        var edges = _edges.ToList();
        return Task.FromResult(new LineageGraph(nodes, edges));
    }

    /// <summary>Return all upstream nodes that feed into <paramref name="nodeId"/>.</summary>
    public Task<IReadOnlyList<LineageNode>> GetUpstreamAsync(string nodeId, CancellationToken ct = default)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result  = new List<LineageNode>();
        WalkUpstream(nodeId, visited, result);
        return Task.FromResult<IReadOnlyList<LineageNode>>(result);
    }

    /// <summary>Return all downstream nodes that <paramref name="nodeId"/> feeds into.</summary>
    public Task<IReadOnlyList<LineageNode>> GetDownstreamAsync(string nodeId, CancellationToken ct = default)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result  = new List<LineageNode>();
        WalkDownstream(nodeId, visited, result);
        return Task.FromResult<IReadOnlyList<LineageNode>>(result);
    }

    /// <summary>Return the lineage sub-graph for a specific topic.</summary>
    public async Task<LineageGraph> GetTopicLineageAsync(string topicName, CancellationToken ct = default)
    {
        var topicId   = $"topic:{topicName}";
        var upstream  = await GetUpstreamAsync(topicId, ct).ConfigureAwait(false);
        var downstream = await GetDownstreamAsync(topicId, ct).ConfigureAwait(false);

        var nodeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { topicId };
        foreach (var n in upstream) nodeIds.Add(n.Id);
        foreach (var n in downstream) nodeIds.Add(n.Id);

        var nodes = _nodes.Values.Where(n => nodeIds.Contains(n.Id)).ToList();
        var edges = _edges.Where(e => nodeIds.Contains(e.SourceId) && nodeIds.Contains(e.TargetId)).ToList();
        return new LineageGraph(nodes, edges);
    }

    /// <summary>Export the lineage graph as a Mermaid flowchart diagram.</summary>
    public Task<string> ExportMermaidAsync(CancellationToken ct = default)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("graph LR");

        foreach (var node in _nodes.Values)
        {
            var shape = node.Kind switch
            {
                LineageNodeKind.Topic             => $"(({SafeId(node.Id)}[\"{node.Name}\"]))",
                LineageNodeKind.Function          => $"{SafeId(node.Id)}[/\"{node.Name}\"/]",
                LineageNodeKind.Connector         => $"{SafeId(node.Id)}[\"{node.Name}\"]",
                LineageNodeKind.MaterializedView  => $"{SafeId(node.Id)}[(\"{node.Name}\")]",
                _                                 => $"{SafeId(node.Id)}(\"{node.Name}\")"
            };
            sb.AppendLine($"    {shape}");
        }

        foreach (var edge in _edges)
        {
            var label = string.IsNullOrEmpty(edge.Label) ? "-->" : $"-->|{edge.Label}|";
            sb.AppendLine($"    {SafeId(edge.SourceId)} {label} {SafeId(edge.TargetId)}");
        }

        return Task.FromResult(sb.ToString());
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Internals
    // ═════════════════════════════════════════════════════════════════════

    private void WalkUpstream(string nodeId, HashSet<string> visited, List<LineageNode> result)
    {
        foreach (var edge in _edges.Where(e => e.TargetId.Equals(nodeId, StringComparison.OrdinalIgnoreCase)))
        {
            if (!visited.Add(edge.SourceId)) continue;
            if (_nodes.TryGetValue(edge.SourceId, out var node)) result.Add(node);
            WalkUpstream(edge.SourceId, visited, result);
        }
    }

    private void WalkDownstream(string nodeId, HashSet<string> visited, List<LineageNode> result)
    {
        foreach (var edge in _edges.Where(e => e.SourceId.Equals(nodeId, StringComparison.OrdinalIgnoreCase)))
        {
            if (!visited.Add(edge.TargetId)) continue;
            if (_nodes.TryGetValue(edge.TargetId, out var node)) result.Add(node);
            WalkDownstream(edge.TargetId, visited, result);
        }
    }

    private static string SafeId(string id) =>
        id.Replace(":", "_").Replace("/", "_").Replace(".", "_").Replace("-", "_");
}
