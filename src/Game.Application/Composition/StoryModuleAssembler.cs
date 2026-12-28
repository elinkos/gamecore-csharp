using Game.Foundation.Abstractions;
using Game.Core.Story;

namespace Game.Application.Composition;

public sealed record StoryModule(
    StoryService Service,
    StoryInvocationAuditService InvocationAudit,
    StoryPresentationService Presentation,
    StoryTimeKeyExpirationService TimeKeyExpiration);

public static class StoryModuleAssembler
{
    public static StoryModule Create(
        GameSession session,
        StoryModuleContext storyContext,
        IContentRepository content,
        IRpgStoryHost runtimeHost)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(storyContext);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(runtimeHost);

        var service = new StoryService(session, runtimeHost);
        return new StoryModule(
            service,
            new StoryInvocationAuditService(
                content,
                service.CommandDispatcher.Descriptors,
                service.ConditionEvaluator.Descriptors),
            new StoryPresentationService(session),
            new StoryTimeKeyExpirationService(storyContext));
    }
}
