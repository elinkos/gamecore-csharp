using Game.Core.Model;

namespace Game.Application;

public static class ProfileStateOwnershipTargets
{
    public const string GlobalMeta = "global_meta";
    public const string SaveSlotRunState = "save_slot_run_state";
}

public static class ProfileStateOwnershipActions
{
    public const string KeepInProfile = "keep_in_profile";
    public const string MoveToGameState = "move_to_game_state";
    public const string RemoveShadowState = "remove_shadow_state";
}

public sealed record ProfileStateOwnershipEntry(
    string StateId,
    string MemberName,
    string CurrentContainer,
    string TargetOwner,
    string RecommendedAction,
    string Rationale);

public sealed record ProfileStateOwnershipReport(
    int EntryCount,
    int GlobalMetaCount,
    int SaveSlotRunStateCount,
    int MoveToGameStateCount,
    int RemoveShadowStateCount,
    IReadOnlyList<ProfileStateOwnershipEntry> Entries);

public sealed class GameProfileOwnershipAuditService
{
    private static readonly IReadOnlyList<ProfileStateOwnershipEntry> ProfileEntries =
    [
        KeepGlobal(
            "achievements",
            nameof(GameProfile.UnlockedAchievementIds),
            "Achievement unlocks are account-style meta progression and already intentionally shared across save slots."),
        KeepGlobal(
            "titles",
            nameof(GameProfile.Titles),
            "Title unlocks and achievement points are meta progression. If equipped titles later affect run combat stats, split only the equipped title selection into run state."),
        KeepGlobal(
            "death_count",
            nameof(GameProfile.DeathCount),
            "Death count is displayed as lifetime profile telemetry and should remain global."),
        KeepGlobal(
            "kill_count",
            nameof(GameProfile.KillCount),
            "Kill count is lifetime profile telemetry and should remain global."),

    ];

    public GameProfileOwnershipAuditService(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
    }

    public ProfileStateOwnershipReport BuildReport()
    {
        var entries = ProfileEntries
            .OrderBy(static entry => entry.TargetOwner, StringComparer.Ordinal)
            .ThenBy(static entry => entry.StateId, StringComparer.Ordinal)
            .ToArray();

        return new ProfileStateOwnershipReport(
            entries.Length,
            entries.Count(static entry => entry.TargetOwner == ProfileStateOwnershipTargets.GlobalMeta),
            entries.Count(static entry => entry.TargetOwner == ProfileStateOwnershipTargets.SaveSlotRunState),
            entries.Count(static entry => entry.RecommendedAction == ProfileStateOwnershipActions.MoveToGameState),
            entries.Count(static entry => entry.RecommendedAction == ProfileStateOwnershipActions.RemoveShadowState),
            entries);
    }

    private static ProfileStateOwnershipEntry KeepGlobal(
        string stateId,
        string memberName,
        string rationale) =>
        new(
            stateId,
            memberName,
            nameof(GameProfile),
            ProfileStateOwnershipTargets.GlobalMeta,
            ProfileStateOwnershipActions.KeepInProfile,
            rationale);

}
