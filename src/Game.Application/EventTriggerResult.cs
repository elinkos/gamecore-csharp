using Game.Core.Event;

namespace Game.Application;

public sealed record EventTriggerResult(
    EventDefinition Definition,
    GameFlowRequest? FlowRequest);
