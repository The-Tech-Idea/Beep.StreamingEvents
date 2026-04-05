using System;
using TheTechIdea.Beep.StreamandEvents.Engine;

namespace TheTechIdea.Beep.StreamandEvents;

internal static class SubscriptionManagementServices
{
    public static ISubscriptionAdminService Create(
        ExclusiveSubscriptionManager exclusiveManager,
        SharedSubscriptionDispatcher sharedDispatcher,
        FailoverSubscriptionManager failoverManager,
        KeySharedRouter keySharedRouter,
        StreamRuntimeSubscriptionCoordinator runtimeSubscriptionCoordinator = null)
    {
        ArgumentNullException.ThrowIfNull(exclusiveManager);
        ArgumentNullException.ThrowIfNull(sharedDispatcher);
        ArgumentNullException.ThrowIfNull(failoverManager);
        ArgumentNullException.ThrowIfNull(keySharedRouter);

        return new SubscriptionManagerFacade(
            new ISubscriptionManagementStrategy[]
            {
                new ExclusiveSubscriptionManagementStrategy(exclusiveManager),
                new SharedSubscriptionManagementStrategy(sharedDispatcher),
                new FailoverSubscriptionManagementStrategy(failoverManager),
                new KeySharedSubscriptionManagementStrategy(keySharedRouter),
            },
            runtimeSubscriptionCoordinator);
    }
}