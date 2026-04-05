using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents;

internal interface IStreamTopicBootstrapRuntime
{
    void RegisterTopic(TopicDescriptor descriptor);

    Task EnsureTopicAsync(string topicName, CancellationToken cancellationToken = default);
}