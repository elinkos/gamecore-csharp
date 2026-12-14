using Game.Core.Affix;
using Game.Core.Definitions;

namespace Game.Core.Persistence;

public sealed record BattleSettlementLedgerRecord(
    IReadOnlyList<BattleSettlementLedgerEntryRecord> Entries);

public sealed record BattleSettlementLedgerEntryRecord(
    string RunId,
    string BattleId,
    string Outcome,
    string Status,
    BattleSettlementLedgerRewardsRecord? Rewards,
    bool ResourcesSynced,
    bool ExperienceApplied,
    IReadOnlyList<string> AppliedExperienceCharacterIds,
    bool CurrencyApplied,
    int AppliedDropCount,
    bool RewardsApplied,
    bool HistoryRecorded,
    long? HistoryEntryNumber,
    bool OutboxEnqueued,
    bool HasSettlementContext = false,
    IReadOnlyList<string>? RewardCharacterIds = null,
    IReadOnlyList<BattleSettlementLedgerPlayerResourceRecord>? PlayerResources = null,
    IReadOnlyList<string>? SelectedCharacterIds = null,
    bool RewardsFinalized = false,
    string? Source = null);

public sealed record BattleSettlementLedgerPlayerResourceRecord(
    string CharacterId,
    int Hp,
    int Mp);

public sealed record BattleSettlementLedgerRewardsRecord(
    int ExperiencePerMember,
    int Silver,
    int Gold,
    IReadOnlyList<BattleSettlementLedgerRewardDropRecord> Drops);

public sealed record BattleSettlementLedgerRewardDropRecord(
    string Kind,
    string ContentId,
    int Quantity,
    IReadOnlyList<BattleSettlementLedgerRewardRollRecord> Rolls);

public sealed record BattleSettlementLedgerRewardRollRecord(
    string Key,
    EquipmentRandomAffixKind Kind,
    IReadOnlyList<AffixDefinition> Affixes);
