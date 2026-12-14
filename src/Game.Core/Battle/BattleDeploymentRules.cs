using Game.Core.Definitions;

namespace Game.Core.Battle;

public sealed record BattleDeploymentSlotReport(
    int PlayerTeam,
    IReadOnlyList<int> SlotIndices,
    IReadOnlyList<int> DuplicateSlotIndices,
    IReadOnlyList<int> NegativeSlotIndices,
    IReadOnlyList<int> MissingSlotIndices)
{
    public int DeploySlotCount => SlotIndices.Count;

    public bool IsValid =>
        DuplicateSlotIndices.Count == 0 &&
        NegativeSlotIndices.Count == 0 &&
        MissingSlotIndices.Count == 0;
}

public static class BattleDeploymentRules
{
    public static BattleDeploymentSlotReport InspectPlayerDeploySlots(
        BattleDefinition battle,
        int playerTeam)
    {
        ArgumentNullException.ThrowIfNull(battle);
        return InspectPlayerDeploySlots(battle.Participants, playerTeam);
    }

    public static BattleDeploymentSlotReport InspectPlayerDeploySlots(
        IEnumerable<BattleParticipantDefinition> participants,
        int playerTeam)
    {
        ArgumentNullException.ThrowIfNull(participants);

        var rawIndices = participants
            .Where(participant => IsPlayerDeploySlot(participant, playerTeam))
            .Select(static participant => participant.PartyIndex!.Value)
            .ToArray();
        var slotIndices = rawIndices
            .Distinct()
            .Order()
            .ToArray();
        var duplicateSlotIndices = rawIndices
            .GroupBy(static index => index)
            .Where(static group => group.Count() > 1)
            .Select(static group => group.Key)
            .Order()
            .ToArray();
        var negativeSlotIndices = slotIndices
            .Where(static index => index < 0)
            .ToArray();
        var nonNegativeSlotIndices = slotIndices
            .Where(static index => index >= 0)
            .ToArray();
        var missingSlotIndices = nonNegativeSlotIndices.Length == 0
            ? []
            : Enumerable
                .Range(0, nonNegativeSlotIndices[^1] + 1)
                .Except(nonNegativeSlotIndices)
                .ToArray();

        return new BattleDeploymentSlotReport(
            playerTeam,
            slotIndices,
            duplicateSlotIndices,
            negativeSlotIndices,
            missingSlotIndices);
    }

    public static int CountPlayerDeploySlots(BattleDefinition battle, int playerTeam) =>
        InspectPlayerDeploySlots(battle, playerTeam).DeploySlotCount;

    public static void EnsureValidPlayerDeploySlots(
        BattleDefinition battle,
        int playerTeam,
        string ownerName)
    {
        ArgumentNullException.ThrowIfNull(battle);
        EnsureValidPlayerDeploySlots(
            InspectPlayerDeploySlots(battle, playerTeam),
            string.IsNullOrWhiteSpace(ownerName) ? $"Battle '{battle.Id}'" : ownerName);
    }

    public static void EnsureValidPlayerDeploySlots(
        BattleDeploymentSlotReport report,
        string ownerName)
    {
        ArgumentNullException.ThrowIfNull(report);
        ownerName = string.IsNullOrWhiteSpace(ownerName) ? "Battle" : ownerName.Trim();

        if (report.NegativeSlotIndices.Count > 0)
        {
            throw new InvalidOperationException(
                $"{ownerName} player deployment partyIndex must be non-negative: {FormatIndices(report.NegativeSlotIndices)}.");
        }

        if (report.DuplicateSlotIndices.Count > 0)
        {
            throw new InvalidOperationException(
                $"{ownerName} player deployment partyIndex must be unique: {FormatIndices(report.DuplicateSlotIndices)}.");
        }

        if (report.MissingSlotIndices.Count > 0)
        {
            throw new InvalidOperationException(
                $"{ownerName} player deployment partyIndex must be contiguous from 0; missing {FormatIndices(report.MissingSlotIndices)}.");
        }
    }

    private static bool IsPlayerDeploySlot(
        BattleParticipantDefinition participant,
        int playerTeam) =>
        participant.Team == playerTeam &&
        participant.PartyIndex is not null &&
        participant.CharacterId is null;

    private static string FormatIndices(IEnumerable<int> indices) =>
        string.Join(", ", indices);
}
