using System.Collections.Generic;

namespace TheTechIdea.Beep.StreamandEvents;

/// <summary>
/// Read-only projection of runtime state used by engine components (cluster router,
/// monitoring) to inspect topics and metric counters without depending on the concrete
/// <c>EventStreamingCoordinator</c>.
/// <para>
/// <b>Category:</b> Internal / engine. Not part of the public streaming API.
/// </para>
/// <para>
/// <b>Valid counter names</b> for <see cref="ReadCounter"/>:
/// <c>published</c>, <c>consumed</c>, <c>failed</c>, <c>retried</c>,
/// <c>dead-lettered</c>, <c>lag</c>, <c>ingress-bytes</c>, <c>egress-bytes</c>.
/// </para>
/// </summary>
public interface IStreamRuntimeReadModel
{
    /// <summary>All topics currently known to the runtime.</summary>
    IEnumerable<TopicDescriptor> AllTopics { get; }

    /// <summary>
    /// Read a named counter for <paramref name="topic"/>.
    /// Returns <c>0</c> when the topic or counter name is unknown.
    /// </summary>
    /// <param name="topic">The topic name to query.</param>
    /// <param name="counterName">
    /// One of: <c>published</c>, <c>consumed</c>, <c>failed</c>,
    /// <c>retried</c>, <c>dead-lettered</c>, <c>lag</c>,
    /// <c>ingress-bytes</c>, <c>egress-bytes</c>.
    /// </param>
    long ReadCounter(string topic, string counterName);
}