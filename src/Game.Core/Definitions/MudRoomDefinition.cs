using Game.Core.Model;

namespace Game.Core.Definitions;

public sealed record MudRoomDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public string Description { get; set; } = "";

    public IReadOnlyList<MudExitDefinition> Exits { get; set; } = [];

    public IReadOnlyList<MudInteractableDefinition> Interactables { get; set; } = [];
}

public sealed record MudExitDefinition
{
    public required string Direction { get; set; }

    public required string TargetRoomId { get; set; }

    public string? Label { get; set; }

    public IReadOnlyList<string> Aliases { get; set; } = [];

    public IReadOnlyList<MudActionConditionDefinition> Conditions { get; set; } = [];
}

public sealed record MudInteractableDefinition
{
    public required string Id { get; set; }

    public required string Name { get; set; }

    public string Command { get; set; } = "interact";

    public string? Description { get; set; }

    public IReadOnlyList<string> Aliases { get; set; } = [];

    public IReadOnlyList<MudActionConditionDefinition> Conditions { get; set; } = [];

    public IReadOnlyList<MudActionEffectDefinition> Effects { get; set; } = [];

    public InteractionExecutionPolicyDefinition Execution { get; set; } = new();

    public InteractionFlowDefinition? Flow { get; set; }
}

public sealed record MudActionConditionDefinition
{
    public required string Type { get; set; }

    public string TargetId { get; set; } = "";

    public int Quantity { get; set; } = 1;

    public int Amount { get; set; }

    public IReadOnlyList<TimeSlot> TimeSlots { get; set; } = [];

    public string? Message { get; set; }
}

public static class MudActionConditionTypes
{
    public const string HasStoryFlag = "has_story_flag";
    public const string MissingStoryFlag = "missing_story_flag";
    public const string HasItem = "has_item";
    public const string HasSilver = "has_silver";
    public const string HasGold = "has_gold";
    public const string TimeSlot = "time_slot";
}

public sealed record MudActionEffectDefinition
{
    public required string Type { get; set; }

    public string TargetId { get; set; } = "";

    public int Quantity { get; set; } = 1;

    public int Amount { get; set; }

    public int TimeSlots { get; set; }

    public int Days { get; set; }

    public string? Text { get; set; }
}

public static class MudActionEffectTypes
{
	public const string Text = "text";
	public const string AdvanceTime = "advance_time";
    public const string AddItem = "add_item";
    public const string RemoveItem = "remove_item";
    public const string AddSilver = "add_silver";
    public const string SpendSilver = "spend_silver";
    public const string AddGold = "add_gold";
    public const string SpendGold = "spend_gold";
    public const string SetStoryFlag = "set_story_flag";
    public const string ClearStoryFlag = "clear_story_flag";
    public const string Journal = "journal";
}
