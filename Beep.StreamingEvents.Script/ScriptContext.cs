using System;
using System.Text.RegularExpressions;

namespace TheTechIdea.Beep.StreamandEvents.Script;

/// <summary>
/// Tracks the current script/session context (active node/tenant/topic).
/// Affects the prompt prefix and can optionally auto-qualify command arguments.
/// </summary>
public sealed class ScriptContext
{
    public string? CurrentNode   { get; private set; }
    public string? CurrentTenant { get; private set; }
    public string? CurrentTopic  { get; private set; }

    public bool HasContext => CurrentNode is not null || CurrentTenant is not null || CurrentTopic is not null;

    public void SetNode(string nodeId)     => CurrentNode   = nodeId.Trim();
    public void SetTenant(string tenantId) => CurrentTenant = tenantId.Trim();
    public void SetTopic(string topicName) => CurrentTopic  = topicName.Trim();

    public void Clear()
    {
        CurrentNode   = null;
        CurrentTenant = null;
        CurrentTopic  = null;
    }

    /// <summary>
    /// Returns the prompt string with context annotations
    /// e.g. "beep [tenant-acme]> " or "beep [topic: orders]> "
    /// </summary>
    public string BuildPrompt()
    {
        if (CurrentTenant is not null && CurrentTopic is not null)
            return $"beep [{CurrentTenant}|{CurrentTopic}]> ";
        if (CurrentTenant is not null)
            return $"beep [{CurrentTenant}]> ";
        if (CurrentTopic is not null)
            return $"beep [topic: {CurrentTopic}]> ";
        if (CurrentNode is not null)
            return $"beep [node: {CurrentNode}]> ";
        return "beep> ";
    }

    /// <summary>
    /// When a tenant is active, injects the tenant prefix into bare topic names in
    /// --topic &lt;value&gt; positions (where value does not already contain '/').
    /// </summary>
    public string ApplyTenantContext(string line)
    {
        if (CurrentTenant is null) return line;

        // Replace "--topic <bare-name>" with "--topic <tenant>/<bare-name>"
        return Regex.Replace(
            line,
            @"(--topic\s+)([^\s/]+)",
            m => m.Groups[1].Value + CurrentTenant + "/" + m.Groups[2].Value);
    }

    /// <summary>
    /// When a topic context is active, injects it as the first positional argument
    /// after produce/consume/stream if not already supplied.
    /// </summary>
    public string ApplyTopicContext(string line)
    {
        if (CurrentTopic is null) return line;

        // If the command starts with produce/consume/stream and no topic arg follows,
        // inject the current topic.
        var trimmed = line.TrimStart();
        foreach (var cmd in new[] { "produce ", "consume ", "stream " })
        {
            if (trimmed.StartsWith(cmd, StringComparison.OrdinalIgnoreCase))
            {
                var rest = trimmed.Substring(cmd.Length).Trim();
                // If there's no argument at all, inject the current topic
                if (string.IsNullOrEmpty(rest))
                    return trimmed.Substring(0, cmd.Length) + CurrentTopic;
            }
        }

        return line;
    }
}
