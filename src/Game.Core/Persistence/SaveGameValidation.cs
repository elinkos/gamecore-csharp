using Game.Core.Definitions;
using Game.Core.Duel;
using Game.Core.Home;
using Game.Core.Model;
using Game.Core.Quest;
using Game.Core.Romance;
using Game.Core.Roster;
using Game.Core.Storage;

using Game.Foundation.Persistence;

namespace Game.Core.Persistence;

/// <summary>
/// 存档语义校验失败时抛出的结构化异常（携带完整错误列表）。
/// 继承 <see cref="InvalidOperationException"/>，以便既有“把恢复失败归为不可用/拒绝”的调用方
/// （如 <c>OnlineCloudSaveService</c>）仍能把它当作恢复期错误处理，而不会让裸
/// <see cref="ArgumentOutOfRangeException"/> 逃逸到宿主。
/// </summary>
public sealed class SaveGameValidationException : InvalidOperationException
{
    public SaveGameValidationException(IReadOnlyList<string> errors)
        : base(BuildMessage(errors))
    {
        Errors = errors;
    }

    /// <summary>逐条错误描述（稳定、可断言）。</summary>
    public IReadOnlyList<string> Errors { get; }

    private static string BuildMessage(IReadOnlyList<string> errors)
    {
        var sample = string.Join("; ", errors.Take(8));
        var suffix = errors.Count > 8 ? "; ..." : string.Empty;
        return $"Save game failed semantic validation ({errors.Count} error(s)): {sample}{suffix}";
    }
}

/// <summary>
/// 存档语义校验：在加载边界统一判定“这份存档能否被安全恢复”。
/// <para>
/// 纯函数式：不读写文件、不依赖引擎、不读时钟。存储层（<c>LocalSaveStore.TryReadEnvelope</c>）
/// 与恢复层（<c>SaveGameService.LoadSave</c>）都执行同一份校验，使
/// <c>TryLoad</c>/<c>CanLoad</c> 与 <c>LoadSave</c> 不再对“有效存档”给出相反答案。
/// </para>
/// <para>
/// 校验范围 = 恢复逻辑会拒绝或会造成崩溃/溢出的字段（货币、数量、等级、经验、次数、日期、枚举），
/// 不是完整性校验（离线核心没有服务端签名/HMAC，正数篡改仍会被原样接受）。
/// 每个字段“校验了什么/为何不校验”的完整清单见
/// <c>docs/test-cases/qa-review-mapping.md</c> 与本次证据日志。
/// </para>
/// </summary>
public static class SaveGameValidation
{
    /// <summary>
    /// 货币字段上限。等于 <see cref="int.MaxValue"/>：离线核心没有服务端兜底，
    /// <c>CurrencyState.AddSilver/AddGold</c> 到达上限后按饱和处理（钳制）而不是抛溢出。
    /// 因此 <c>int.MaxValue</c> 是合法存档值，校验不拒绝它。
    /// </summary>
    public const int MaxCurrencyAmount = int.MaxValue;

    /// <summary>
    /// 存档内日期型字段的核心约定：**禁止 <see cref="DateTimeKind.Local"/>**。
    /// <para>
    /// 实测既有写入点：生产代码用 <c>DateTimeOffset.Date</c> / <c>DateTimeOffset.DateTime</c>（产出
    /// <see cref="DateTimeKind.Unspecified"/>），哨兵值 <see cref="DateTime.MinValue"/> 也是 Unspecified；
    /// 既有测试与部分调用方直接取系统 UTC 时钟的日期部分（产出 <see cref="DateTimeKind.Utc"/>）。
    /// 二者都表示绝对的 UTC 日期，差别只在 Kind 标记；真正会随宿主时区漂移、破坏每日重置与存档语义的是
    /// <see cref="DateTimeKind.Local"/>。因此“核心约定”落成：日期语义按 UTC 日计，Kind 只能是
    /// Unspecified 或 Utc，绝不落 Local（见 <c>LocalSaveTimeZoneTests</c> 的 UTC 瞬间/偏移保真断言）。
    /// </para>
    /// </summary>
    public const DateTimeKind ForbiddenTimestampKind = DateTimeKind.Local;

    /// <summary>
    /// 家园等级 / 建筑等级上限。依据：<see cref="HomeState"/> 注释写明家园等级 1-5，
    /// <see cref="BuildingDefinition.MaxLevel"/> 默认 5，<c>HomeService.UpgradeBuilding</c> 也在 5 级封顶。
    /// </summary>
    public const int MaxHomeLevel = 5;

    /// <summary>
    /// 深层集合（战斗记录条目/掉落/单位/事件、结算条目、卡牌事件等）的长度上限。
    /// <para>
    /// 这些集合在游戏里没有定义条数上限，此值**只防极端长度造成的类型/内存风险，不代表游戏平衡上限**；
    /// 真实存档远低于它（常规战斗 1 条历史、牌组 20~52 张、事件数十条）。
    /// 超长时直接判非法，避免在校验/恢复阶段遍历攻击者构造的巨型数组。
    /// </para>
    /// </summary>
    public const int MaxPersistedCollectionCount = 100_000;

    public static bool TryValidate(SaveGame saveGame, out IReadOnlyList<string> errors)
    {
        ArgumentNullException.ThrowIfNull(saveGame);
        var list = new List<string>();
        Validate(saveGame, list);
        errors = list;
        return list.Count == 0;
    }

    public static void EnsureValid(SaveGame saveGame)
    {
        if (!TryValidate(saveGame, out var errors))
        {
            throw new SaveGameValidationException(errors);
        }
    }

    private static void Validate(SaveGame saveGame, List<string> errors)
    {
        ValidateCurrency(saveGame.Currency, errors);
        ValidateAdventure(saveGame.Adventure, errors);
        ValidateClock(saveGame.Clock, errors);
        ValidateInventory("Inventory", saveGame.Inventory, errors);
        if (saveGame.Chest is not null)
        {
            ValidateInventory("Chest.Inventory", saveGame.Chest.Inventory, errors);
        }

        CheckAtLeast(errors, "EquipmentInstanceFactory.NextNumber", saveGame.EquipmentInstanceFactory.NextNumber, 1);

        foreach (var character in saveGame.Characters)
        {
            ValidateCharacter(character, errors);
        }

        if (saveGame.Quests is not null)
        {
            ValidateQuests(saveGame.Quests, errors);
        }

        if (saveGame.RunFeatureStates is not null)
        {
            ValidateRunFeatureStates(saveGame.RunFeatureStates, errors);
        }

        // 深层状态（v46 存档已包含）：恢复逻辑在 BattleHistoryEntry.Restore / 结算账构造器 /
        // RomanceTargetState.Restore / CardDuelStateOwner.Restore 里会抛裸异常，
        // 这里先判定，让 TryLoad/CanLoad 与 LoadSave 对“可加载”给出一致答案。
        if (saveGame.BattleHistory is not null)
        {
            ValidateBattleHistory(saveGame.BattleHistory, errors);
        }

        if (saveGame.BattleSettlementLedger is not null)
        {
            ValidateBattleSettlementLedger(saveGame.BattleSettlementLedger, errors);
        }

        if (saveGame.RomanceState is not null)
        {
            ValidateRomance(saveGame.RomanceState, errors);
        }

        if (saveGame.ExtensionStates is not null)
        {
            ValidateExtensionStates(saveGame.ExtensionStates, errors);
        }
    }

    private static void ValidateExtensionStates(GameExtensionStateRecord extensionStates, List<string> errors)
    {
        if (extensionStates.Entries is null)
        {
            errors.Add("ExtensionStates.Entries is required when ExtensionStates is present.");
            return;
        }

        if (extensionStates.Entries.Count > MaxPersistedCollectionCount)
        {
            errors.Add(
                $"ExtensionStates.Entries count ({extensionStates.Entries.Count}) exceeds maximum {MaxPersistedCollectionCount}.");
            return;
        }

        foreach (var entry in extensionStates.Entries)
        {
            if (string.IsNullOrWhiteSpace(entry.Key))
            {
                errors.Add("ExtensionStates.Entries contains an empty module id.");
                break;
            }

            if (entry.Value is null)
            {
                errors.Add($"ExtensionStates.Entries['{entry.Key}'] has a null payload.");
                break;
            }
        }
    }

    private static void ValidateCurrency(CurrencyRecord currency, List<string> errors)
    {
        CheckRange(errors, "Currency.Silver", currency.Silver, 0, MaxCurrencyAmount);
        CheckRange(errors, "Currency.Gold", currency.Gold, 0, MaxCurrencyAmount);
    }

    private static void ValidateAdventure(AdventureStateRecord adventure, List<string> errors)
    {
        CheckAtLeast(errors, "Adventure.Round", adventure.Round, 1);
        CheckEnum(errors, "Adventure.Difficulty", adventure.Difficulty);
        CheckEnum(errors, "Adventure.RunMode", adventure.RunMode);
    }

    private static void ValidateClock(ClockRecord clock, List<string> errors)
    {
        CheckAtLeast(errors, "Clock.Year", clock.Year, 1);
        CheckRange(errors, "Clock.Month", clock.Month, 1, ClockState.MonthsPerYear);
        CheckRange(errors, "Clock.Day", clock.Day, 1, ClockState.DaysPerMonth);
        CheckEnum(errors, "Clock.TimeSlot", clock.TimeSlot);
    }

    private static void ValidateInventory(string path, InventoryRecord inventory, List<string> errors)
    {
        CheckAtLeast(errors, $"{path}.NextEntryNumber", inventory.NextEntryNumber, 1);
        foreach (var entry in inventory.Entries)
        {
            CheckAtLeast(errors, $"{path}.Entry.EntryNumber", entry.EntryNumber, 1);
            if (entry is StackInventoryEntryRecord stack)
            {
                CheckAtLeast(errors, $"{path}.Entry['{stack.ItemDefinitionId}'].Quantity", stack.Quantity, 1);
            }
        }
    }

    private static void ValidateCharacter(CharacterRecord character, List<string> errors)
    {
        var path = $"Characters['{character.Id}']";
        CheckAtLeast(errors, $"{path}.Level", character.Level, 1);
        CheckAtLeast(errors, $"{path}.Experience", character.Experience, 0);
        CheckAtLeast(errors, $"{path}.UnspentStatPoints", character.UnspentStatPoints, 0);
        if (character.CurrentHp is { } hp)
        {
            CheckAtLeast(errors, $"{path}.CurrentHp", hp, 0);
        }

        if (character.CurrentMp is { } mp)
        {
            CheckAtLeast(errors, $"{path}.CurrentMp", mp, 0);
        }

        foreach (var skill in character.ExternalSkills)
        {
            CheckAtLeast(errors, $"{path}.ExternalSkill['{skill.ExternalSkillDefinitionId}'].Level", skill.Level, 1);
            CheckAtLeast(errors, $"{path}.ExternalSkill['{skill.ExternalSkillDefinitionId}'].Exp", skill.Exp, 0);
        }

        foreach (var skill in character.InternalSkills)
        {
            CheckAtLeast(errors, $"{path}.InternalSkill['{skill.InternalSkillDefinitionId}'].Level", skill.Level, 1);
            CheckAtLeast(errors, $"{path}.InternalSkill['{skill.InternalSkillDefinitionId}'].Exp", skill.Exp, 0);
        }
    }

    private static void ValidateQuests(QuestState quests, List<string> errors)
    {
        CheckTimestampKind(errors, "Quests.LastDailyReset", quests.LastDailyReset);
        foreach (var quest in quests.ActiveQuests.Values)
        {
            CheckTimestampKind(errors, $"Quests.Active['{quest.QuestId}'].AcceptedTime", quest.AcceptedTime);
        }
    }

    private static void ValidateRunFeatureStates(RunFeatureStatesRecord features, List<string> errors)
    {
        CheckAtLeast(errors, "Alchemist.AlchemyLevel", features.Alchemist.AlchemyLevel, 1);
        CheckAtLeast(errors, "Alchemist.AlchemyExp", features.Alchemist.AlchemyExp, 0);
        CheckAtLeast(errors, "Alchemist.SmithingLevel", features.Alchemist.SmithingLevel, 1);
        CheckAtLeast(errors, "Alchemist.SmithingExp", features.Alchemist.SmithingExp, 0);

        // 家园等级/建筑等级：1-5 级（HomeState 注释；BuildingDefinition.MaxLevel 默认 5）。
        ValidateHome(features.Home, errors);

        foreach (var visit in features.Venues.VisitCounts)
        {
            CheckAtLeast(errors, $"Venues.VisitCounts['{visit.Key}']", visit.Value, 0);
        }

        CheckAtLeast(errors, "Formations.SkillLevel", features.Formations.SkillLevel, 0);
        CheckAtLeast(errors, "Formations.SkillExp", features.Formations.SkillExp, 0);

        ValidateDungeon(features.Dungeons, errors);
        ValidateActivity(features.Activities, errors);

        foreach (var proficiency in features.Skills.SkillProficiency)
        {
            CheckAtLeast(errors, $"Skills.SkillProficiency['{proficiency.Key}']", proficiency.Value, 0);
        }

        CheckAtLeast(errors, "Skills.SkillTreeLevel", features.Skills.SkillTreeLevel, 0);
        CheckAtLeast(errors, "Skills.MaxEnergy", features.Skills.MaxEnergy, 0);

        foreach (var bonus in features.SkillMastery.MaxLevelBonuses)
        {
            CheckAtLeast(errors, $"SkillMastery['{bonus.Key}']", bonus.Value, 0);
        }

        ValidateWarehouse(features.Warehouse, errors);
        ValidateEconomy(features.Economy, errors);

        foreach (var artifact in features.Artifacts.Artifacts)
        {
            var path = $"Artifacts['{artifact.Id}']";
            CheckAtLeast(errors, $"{path}.Level", artifact.Level, 1);
            CheckAtLeast(errors, $"{path}.Experience", artifact.Experience, 0);
        }

        foreach (var mount in features.Mounts.Mounts)
        {
            var path = $"Mounts['{mount.InstanceId}']";
            CheckAtLeast(errors, $"{path}.Level", mount.Level, 1);
            CheckAtLeast(errors, $"{path}.Experience", mount.Experience, 0);
            CheckRange(errors, $"{path}.Loyalty", mount.Loyalty, 0, 100);
            CheckAtLeast(errors, $"{path}.StaminaCurrent", mount.StaminaCurrent, 0);
        }

        CheckAtLeast(errors, "Mounts.StableLevel", features.Mounts.StableLevel, 0);

        foreach (var companion in features.Roster.Companions)
        {
            var path = $"Roster['{companion.InstanceId}']";
            CheckEnum(errors, $"{path}.Quality", companion.Quality);
            CheckAtLeast(errors, $"{path}.Level", companion.Level, 1);
            CheckAtLeast(errors, $"{path}.Experience", companion.Experience, 0);
        }

        CheckAtLeast(errors, "Roster.ActivePresetIndex", features.Roster.ActivePresetIndex, 0);

        foreach (var boss in features.WorldBoss.ActiveBosses)
        {
            var path = $"WorldBoss['{boss.DefinitionId}']";
            CheckAtLeast(errors, $"{path}.CurrentHp", boss.CurrentHp, 0);
            // CurrentPhaseIndex 以 -1 表示“尚未进入任何阶段”，因此下限是 -1。
            CheckAtLeast(errors, $"{path}.CurrentPhaseIndex", boss.CurrentPhaseIndex, -1);
            CheckAtLeast(errors, $"{path}.TotalDamageDealt", boss.TotalDamageDealt, 0);
        }

        foreach (var ranking in features.WorldBoss.PlayerDamageRankings)
        {
            CheckAtLeast(errors, $"WorldBoss.PlayerDamageRankings['{ranking.Key}']", ranking.Value, 0);
        }

        CheckAtLeast(errors, "WorldBoss.DefeatCount", features.WorldBoss.DefeatCount, 0);
        CheckTimestampKind(errors, "WorldBoss.LastDefeatedTime", features.WorldBoss.LastDefeatedTime);

        if (features.CardDuel is not null)
        {
            ValidateCardDuel(features.CardDuel, errors);
        }
    }

    private static void ValidateDungeon(DungeonStateRecord dungeon, List<string> errors)
    {
        foreach (var completion in dungeon.DailyCompletions)
        {
            CheckAtLeast(errors, $"Dungeons.DailyCompletions['{completion.Key}']", completion.Value, 0);
        }

        foreach (var claim in dungeon.DailyClaims)
        {
            CheckAtLeast(errors, $"Dungeons.DailyClaims['{claim.Key}']", claim.Value, 0);
        }

        CheckTimestampKind(errors, "Dungeons.LastDailyReset", dungeon.LastDailyReset);
    }

    private static void ValidateActivity(ActivityStateRecord activity, List<string> errors)
    {
        foreach (var record in activity.Records)
        {
            CheckAtLeast(errors, $"Activities.Records['{record.Key}'].CompletionCount", record.Value.CompletionCount, 0);
        }

        CheckAtLeast(errors, "Activities.DailyActivityPoints", activity.DailyActivityPoints, 0);
        CheckAtLeast(errors, "Activities.WeeklyActivityPoints", activity.WeeklyActivityPoints, 0);
        CheckAtLeast(errors, "Activities.TotalDailyPointsEarned", activity.TotalDailyPointsEarned, 0);
        CheckAtLeast(errors, "Activities.TotalWeeklyPointsEarned", activity.TotalWeeklyPointsEarned, 0);
        CheckAtLeast(errors, "Activities.ConsecutiveSignInDays", activity.ConsecutiveSignInDays, 0);
        CheckAtLeast(errors, "Activities.TotalSignInDays", activity.TotalSignInDays, 0);

        CheckTimestampKind(errors, "Activities.LastDailyReset", activity.LastDailyReset);
        CheckTimestampKind(errors, "Activities.LastWeeklyReset", activity.LastWeeklyReset);
        CheckTimestampKind(errors, "Activities.LastSignInDate", activity.LastSignInDate);
    }

    private static void ValidateWarehouse(WarehouseStateRecord warehouse, List<string> errors)
    {
        ValidateStorageSection("Warehouse.Personal", warehouse.Personal, errors);
        ValidateStorageSection("Warehouse.Guild", warehouse.Guild, errors);
        ValidateStorageSection("Warehouse.MaterialBag", warehouse.MaterialBag, errors);

        foreach (var extension in warehouse.Extensions)
        {
            var path = $"Warehouse.Extensions['{extension.Key}']";
            CheckEnum(errors, $"{path}.Quality", extension.Value.Quality);
            CheckEnum(errors, $"{path}.BindType", extension.Value.BindType);
            CheckAtLeast(errors, $"{path}.DurabilityCurrent", extension.Value.DurabilityCurrent, 0);
            CheckAtLeast(errors, $"{path}.DurabilityMax", extension.Value.DurabilityMax, 0);
        }
    }

    private static void ValidateStorageSection(string path, StorageSectionRecord section, List<string> errors)
    {
        CheckAtLeast(errors, $"{path}.MaxSlots", section.MaxSlots, 0);
        foreach (var slot in section.Slots)
        {
            CheckAtLeast(errors, $"{path}.Slot.Quantity", slot.Quantity, 0);
        }
    }

    private static void ValidateEconomy(EconomyStateRecord economy, List<string> errors)
    {
        CheckAtLeast(errors, "Economy.Copper", economy.Copper, 0);
        CheckAtLeast(errors, "Economy.Silver", economy.Silver, 0);
        CheckAtLeast(errors, "Economy.Gold", economy.Gold, 0);
        CheckAtLeast(errors, "Economy.SpiritStone", economy.SpiritStone, 0);

        foreach (var stock in economy.MarketStock)
        {
            CheckAtLeast(errors, $"Economy.MarketStock['{stock.Key}']", stock.Value, 0);
        }

        if (double.IsNaN(economy.PriceMultiplier) || double.IsInfinity(economy.PriceMultiplier) || economy.PriceMultiplier < 0)
        {
            errors.Add($"Economy.PriceMultiplier must be a finite non-negative number, was {economy.PriceMultiplier}.");
        }

        CheckTimestampKind(errors, "Economy.LastRestockDate", economy.LastRestockDate);
    }

    private static void ValidateHome(HomeStateRecord? home, List<string> errors)
    {
        // 缺失 Home 记录时 HomeStateOwner.Restore 会返回默认家园，属可恢复旧档，不拒绝。
        if (home is null)
        {
            return;
        }

        CheckRange(errors, "Home.Level", home.Level, 1, MaxHomeLevel);
        // 灵气值以 int 为上限（类型上限），加载不参与算术，无溢出风险。
        CheckAtLeast(errors, "Home.SpiritEnergy", home.SpiritEnergy, 0);
        CheckAtLeast(errors, "Home.MaxSpiritEnergy", home.MaxSpiritEnergy, 0);
        if (home.BuildingLevels is null)
        {
            // HomeStateOwner.Restore 直接 foreach record.BuildingLevels，null 会抛 NullReferenceException。
            errors.Add("Home.BuildingLevels must not be null.");
            return;
        }

        foreach (var building in home.BuildingLevels)
        {
            CheckEnum(errors, $"Home.BuildingLevels.Key[{building.Key}]", building.Key);
            CheckRange(errors, $"Home.BuildingLevels['{building.Key}']", building.Value, 0, MaxHomeLevel);
        }
    }

    private static void ValidateBattleHistory(BattleHistoryRecord history, List<string> errors)
    {
        CheckAtLeast(errors, "BattleHistory.NextEntryNumber", history.NextEntryNumber, 1);
        CheckAtLeast(errors, "BattleHistory.NextRunNumber", history.NextRunNumber, 1);
        if (!CheckList(errors, "BattleHistory.Entries", history.Entries))
        {
            return;
        }

        for (var index = 0; index < history.Entries.Count; index++)
        {
            ValidateBattleHistoryEntry(history.Entries[index], $"BattleHistory.Entries[{index}]", errors);
        }
    }

    private static void ValidateBattleHistoryEntry(
        BattleHistoryEntryRecord entry,
        string path,
        List<string> errors)
    {
        if (entry is null)
        {
            errors.Add($"{path} must not be null.");
            return;
        }

        CheckAtLeast(errors, $"{path}.EntryNumber", entry.EntryNumber, 1);
        CheckRequiredText(errors, $"{path}.RunId", entry.RunId);
        if (entry.Timestamp is null)
        {
            errors.Add($"{path}.Timestamp must not be null.");
        }
        else
        {
            // 战斗记录内嵌的时钟快照与顶层 Clock 同一规则（Restore 会原样保存）。
            CheckAtLeast(errors, $"{path}.Timestamp.Year", entry.Timestamp.Year, 1);
            CheckRange(errors, $"{path}.Timestamp.Month", entry.Timestamp.Month, 1, ClockState.MonthsPerYear);
            CheckRange(errors, $"{path}.Timestamp.Day", entry.Timestamp.Day, 1, ClockState.DaysPerMonth);
            CheckEnum(errors, $"{path}.Timestamp.TimeSlot", entry.Timestamp.TimeSlot);
        }

        CheckRequiredText(errors, $"{path}.Kind", entry.Kind);
        CheckRequiredText(errors, $"{path}.Source", entry.Source);
        CheckRequiredText(errors, $"{path}.Outcome", entry.Outcome);
        CheckRequiredText(errors, $"{path}.BattleId", entry.BattleId);
        // EncounterId 可空（Restore 不校验、不影响加载）。
        CheckIdList(errors, $"{path}.SelectedCharacterIds", entry.SelectedCharacterIds, required: true);

        if (entry.Settlement is not null)
        {
            ValidateBattleHistorySettlement(entry.Settlement, $"{path}.Settlement", errors);
        }

        if (entry.Projection is not null)
        {
            CheckAtLeast(errors, $"{path}.Projection.EffectCount", entry.Projection.EffectCount, 0);
        }

        if (entry.Session is not null)
        {
            ValidateBattleHistorySession(entry.Session, $"{path}.Session", errors);
        }
    }

    private static void ValidateBattleHistorySettlement(
        BattleHistorySettlementRecord settlement,
        string path,
        List<string> errors)
    {
        CheckRange(errors, $"{path}.ExperiencePerMember", settlement.ExperiencePerMember, 0, int.MaxValue);
        CheckRange(errors, $"{path}.Silver", settlement.Silver, 0, MaxCurrencyAmount);
        CheckRange(errors, $"{path}.Gold", settlement.Gold, 0, MaxCurrencyAmount);

        if (!CheckList(errors, $"{path}.Drops", settlement.Drops))
        {
            return;
        }

        for (var index = 0; index < settlement.Drops.Count; index++)
        {
            var drop = settlement.Drops[index];
            var dropPath = $"{path}.Drops[{index}]";
            if (drop is null)
            {
                errors.Add($"{dropPath} must not be null.");
                continue;
            }

            CheckRequiredText(errors, $"{dropPath}.Kind", drop.Kind);
            CheckRequiredText(errors, $"{dropPath}.ContentId", drop.ContentId);
            CheckAtLeast(errors, $"{dropPath}.Quantity", drop.Quantity, 1);

            if (!CheckList(errors, $"{dropPath}.Rolls", drop.Rolls))
            {
                continue;
            }

            for (var rollIndex = 0; rollIndex < drop.Rolls.Count; rollIndex++)
            {
                var roll = drop.Rolls[rollIndex];
                var rollPath = $"{dropPath}.Rolls[{rollIndex}]";
                if (roll is null)
                {
                    errors.Add($"{rollPath} must not be null.");
                    continue;
                }

                CheckRequiredText(errors, $"{rollPath}.Key", roll.Key);
                CheckRequiredText(errors, $"{rollPath}.Kind", roll.Kind);
            }
        }
    }

    private static void ValidateBattleHistorySession(
        BattleHistorySessionSummaryRecord session,
        string path,
        List<string> errors)
    {
        CheckAtLeast(errors, $"{path}.GridWidth", session.GridWidth, 1);
        CheckAtLeast(errors, $"{path}.GridHeight", session.GridHeight, 1);
        CheckRequiredText(errors, $"{path}.Topology", session.Topology);
        CheckAtLeast(errors, $"{path}.Tick", session.Tick, 0);
        CheckAtLeast(errors, $"{path}.ActionCount", session.ActionCount, 0);
        CheckAtLeast(errors, $"{path}.EventCount", session.EventCount, 0);
        // RandomSeed 任意 int 都是合法种子。

        if (CheckList(errors, $"{path}.InitialUnits", session.InitialUnits))
        {
            for (var index = 0; index < session.InitialUnits.Count; index++)
            {
                ValidateBattleHistoryUnit(session.InitialUnits[index], $"{path}.InitialUnits[{index}]", errors);
            }
        }

        if (CheckList(errors, $"{path}.FinalUnits", session.FinalUnits))
        {
            for (var index = 0; index < session.FinalUnits.Count; index++)
            {
                ValidateBattleHistoryUnit(session.FinalUnits[index], $"{path}.FinalUnits[{index}]", errors);
            }
        }

        if (CheckList(errors, $"{path}.EventCounts", session.EventCounts))
        {
            for (var index = 0; index < session.EventCounts.Count; index++)
            {
                var count = session.EventCounts[index];
                var countPath = $"{path}.EventCounts[{index}]";
                if (count is null)
                {
                    errors.Add($"{countPath} must not be null.");
                    continue;
                }

                CheckRequiredText(errors, $"{countPath}.Kind", count.Kind);
                CheckAtLeast(errors, $"{countPath}.Count", count.Count, 0);
            }
        }

        if (CheckList(errors, $"{path}.EventTrace", session.EventTrace))
        {
            for (var index = 0; index < session.EventTrace.Count; index++)
            {
                ValidateBattleHistoryEventTrace(session.EventTrace[index], $"{path}.EventTrace[{index}]", errors);
            }
        }

        // CommandTrace 为 null 合法（旧存档/非完整录制），Restore 用 ?? [] 兜底。
        if (session.CommandTrace is null || !CheckList(errors, $"{path}.CommandTrace", session.CommandTrace))
        {
            return;
        }

        for (var index = 0; index < session.CommandTrace.Count; index++)
        {
            ValidateBattleHistoryCommandTrace(session.CommandTrace[index], $"{path}.CommandTrace[{index}]", errors);
        }
    }

    private static void ValidateBattleHistoryUnit(
        BattleHistoryUnitSnapshotRecord unit,
        string path,
        List<string> errors)
    {
        if (unit is null)
        {
            errors.Add($"{path} must not be null.");
            return;
        }

        // Name 空白时 Restore 回退到 CharacterId，因此不强制非空。
        CheckRequiredText(errors, $"{path}.UnitId", unit.UnitId);
        CheckRequiredText(errors, $"{path}.CharacterId", unit.CharacterId);
        CheckRequiredText(errors, $"{path}.Facing", unit.Facing);
        CheckAtLeast(errors, $"{path}.MaxHp", unit.MaxHp, 1);
        CheckAtLeast(errors, $"{path}.Hp", unit.Hp, 0);
        CheckAtLeast(errors, $"{path}.MaxMp", unit.MaxMp, 0);
        CheckAtLeast(errors, $"{path}.Mp", unit.Mp, 0);
        CheckAtLeast(errors, $"{path}.Rage", unit.Rage, 0);
        if (double.IsNaN(unit.ActionGauge) || double.IsInfinity(unit.ActionGauge) || unit.ActionGauge < 0)
        {
            errors.Add($"{path}.ActionGauge must be a finite non-negative number, was {unit.ActionGauge}.");
        }

        CheckList(errors, $"{path}.BuffIds", unit.BuffIds);
    }

    private static void ValidateBattleHistoryEventTrace(
        BattleHistoryEventTraceRecord trace,
        string path,
        List<string> errors)
    {
        if (trace is null)
        {
            errors.Add($"{path} must not be null.");
            return;
        }

        CheckAtLeast(errors, $"{path}.Index", trace.Index, 1);
        CheckRequiredText(errors, $"{path}.Kind", trace.Kind);
        CheckRequiredText(errors, $"{path}.UnitId", trace.UnitId);
        if (trace.Damage is { } damage)
        {
            CheckAtLeast(errors, $"{path}.Damage", damage, 0);
        }

        if (trace.RestoredHp is { } restoredHp)
        {
            CheckAtLeast(errors, $"{path}.RestoredHp", restoredHp, 0);
        }

        if (trace.RestoredMp is { } restoredMp)
        {
            CheckAtLeast(errors, $"{path}.RestoredMp", restoredMp, 0);
        }
    }

    private static void ValidateBattleHistoryCommandTrace(
        BattleHistoryCommandTraceRecord trace,
        string path,
        List<string> errors)
    {
        if (trace is null)
        {
            errors.Add($"{path} must not be null.");
            return;
        }

        CheckAtLeast(errors, $"{path}.Index", trace.Index, 1);
        CheckAtLeast(errors, $"{path}.Tick", trace.Tick, 0);
        CheckAtLeast(errors, $"{path}.ActionSerial", trace.ActionSerial, 0);
        CheckRequiredText(errors, $"{path}.Kind", trace.Kind);
        CheckRequiredText(errors, $"{path}.UnitId", trace.UnitId);
        // Restore 在“只有 X 没有 Y”（或反之）时抛 InvalidOperationException。
        CheckPositionPair(errors, $"{path}.SourceX", $"{path}.SourceY", trace.SourceX, trace.SourceY);
        CheckPositionPair(errors, $"{path}.TargetX", $"{path}.TargetY", trace.TargetX, trace.TargetY);
        CheckAtLeast(errors, $"{path}.EventStartIndex", trace.EventStartIndex, 0);
        CheckAtLeast(errors, $"{path}.EventCount", trace.EventCount, 0);

        if (!CheckList(errors, $"{path}.Path", trace.Path))
        {
            return;
        }

        for (var index = 0; index < trace.Path.Count; index++)
        {
            if (trace.Path[index] is null)
            {
                errors.Add($"{path}.Path[{index}] must not be null.");
            }
        }
    }

    private static void ValidateBattleSettlementLedger(BattleSettlementLedgerRecord ledger, List<string> errors)
    {
        // 结算账 Entries 为 null 时 Restore 用 ?? [] 当空账处理，属合法旧档。
        if (ledger.Entries is null || !CheckList(errors, "BattleSettlementLedger.Entries", ledger.Entries))
        {
            return;
        }

        for (var index = 0; index < ledger.Entries.Count; index++)
        {
            ValidateBattleSettlementLedgerEntry(
                ledger.Entries[index],
                $"BattleSettlementLedger.Entries[{index}]",
                errors);
        }
    }

    private static void ValidateBattleSettlementLedgerEntry(
        BattleSettlementLedgerEntryRecord entry,
        string path,
        List<string> errors)
    {
        if (entry is null)
        {
            errors.Add($"{path} must not be null.");
            return;
        }

        CheckRequiredText(errors, $"{path}.RunId", entry.RunId);
        CheckRequiredText(errors, $"{path}.BattleId", entry.BattleId);
        CheckRequiredText(errors, $"{path}.Outcome", entry.Outcome);
        CheckRequiredText(errors, $"{path}.Status", entry.Status);
        if (!string.IsNullOrWhiteSpace(entry.Status) &&
            !string.Equals(entry.Status, BattleSettlementLedgerStatuses.Pending, StringComparison.Ordinal) &&
            !string.Equals(entry.Status, BattleSettlementLedgerStatuses.Completed, StringComparison.Ordinal))
        {
            errors.Add(
                $"{path}.Status must be '{BattleSettlementLedgerStatuses.Pending}' or " +
                $"'{BattleSettlementLedgerStatuses.Completed}', was '{entry.Status}'.");
        }

        CheckAtLeast(errors, $"{path}.AppliedDropCount", entry.AppliedDropCount, 0);
        if (entry.HistoryEntryNumber is { } historyEntryNumber)
        {
            CheckAtLeast(errors, $"{path}.HistoryEntryNumber", historyEntryNumber, 1);
        }

        CheckIdList(
            errors,
            $"{path}.AppliedExperienceCharacterIds",
            entry.AppliedExperienceCharacterIds,
            required: true);
        CheckIdList(errors, $"{path}.RewardCharacterIds", entry.RewardCharacterIds, required: false);
        CheckIdList(errors, $"{path}.SelectedCharacterIds", entry.SelectedCharacterIds, required: false);

        if (entry.PlayerResources is not null && CheckList(errors, $"{path}.PlayerResources", entry.PlayerResources))
        {
            for (var index = 0; index < entry.PlayerResources.Count; index++)
            {
                var resource = entry.PlayerResources[index];
                var resourcePath = $"{path}.PlayerResources[{index}]";
                if (resource is null)
                {
                    errors.Add($"{resourcePath} must not be null.");
                    continue;
                }

                CheckRequiredText(errors, $"{resourcePath}.CharacterId", resource.CharacterId);
                CheckAtLeast(errors, $"{resourcePath}.Hp", resource.Hp, 0);
                CheckAtLeast(errors, $"{resourcePath}.Mp", resource.Mp, 0);
            }
        }

        if (entry.Rewards is not null)
        {
            ValidateBattleSettlementLedgerRewards(entry.Rewards, $"{path}.Rewards", errors);
        }
    }

    private static void ValidateBattleSettlementLedgerRewards(
        BattleSettlementLedgerRewardsRecord rewards,
        string path,
        List<string> errors)
    {
        CheckRange(errors, $"{path}.ExperiencePerMember", rewards.ExperiencePerMember, 0, int.MaxValue);
        CheckRange(errors, $"{path}.Silver", rewards.Silver, 0, MaxCurrencyAmount);
        CheckRange(errors, $"{path}.Gold", rewards.Gold, 0, MaxCurrencyAmount);

        if (!CheckList(errors, $"{path}.Drops", rewards.Drops))
        {
            return;
        }

        for (var index = 0; index < rewards.Drops.Count; index++)
        {
            var drop = rewards.Drops[index];
            var dropPath = $"{path}.Drops[{index}]";
            if (drop is null)
            {
                errors.Add($"{dropPath} must not be null.");
                continue;
            }

            CheckRequiredText(errors, $"{dropPath}.Kind", drop.Kind);
            CheckRequiredText(errors, $"{dropPath}.ContentId", drop.ContentId);
            CheckAtLeast(errors, $"{dropPath}.Quantity", drop.Quantity, 1);

            // Rolls 为 null 合法（Restore 用 ?? [] 当空词条）。
            if (drop.Rolls is null || !CheckList(errors, $"{dropPath}.Rolls", drop.Rolls))
            {
                continue;
            }

            for (var rollIndex = 0; rollIndex < drop.Rolls.Count; rollIndex++)
            {
                var roll = drop.Rolls[rollIndex];
                var rollPath = $"{dropPath}.Rolls[{rollIndex}]";
                if (roll is null)
                {
                    errors.Add($"{rollPath} must not be null.");
                    continue;
                }

                CheckRequiredText(errors, $"{rollPath}.Key", roll.Key);
                CheckEnum(errors, $"{rollPath}.Kind", roll.Kind);
                // Affixes 是内容定义对象，加载路径不 Resolve/不执行，语义校验属内容层，这里豁免。
            }
        }
    }

    private static void ValidateRomance(RomanceStateRecord romance, List<string> errors)
    {
        // Targets 为 null 合法（没有情缘目标）。
        if (romance.Targets is null)
        {
            return;
        }

        if (romance.Targets.Count > MaxPersistedCollectionCount)
        {
            errors.Add(
                $"Romance.Targets must contain at most {MaxPersistedCollectionCount} items, " +
                $"was {romance.Targets.Count}.");
        }

        foreach (var (targetId, target) in romance.Targets)
        {
            var path = $"Romance.Targets['{targetId}']";
            if (string.IsNullOrWhiteSpace(targetId))
            {
                errors.Add("Romance.Targets.Key must be a non-empty string.");
            }

            if (target is null)
            {
                errors.Add($"{path} must not be null.");
                continue;
            }

            // Restore 会静默 Clamp 到 0..MaxValue：越界值属篡改，必须拒绝而不是悄悄改写。
            CheckRange(errors, $"{path}.Affection", target.Affection, RomanceTargetState.MinValue, RomanceTargetState.MaxValue);
            CheckRange(errors, $"{path}.Trust", target.Trust, RomanceTargetState.MinValue, RomanceTargetState.MaxValue);
            CheckRange(errors, $"{path}.Jealousy", target.Jealousy, RomanceTargetState.MinValue, RomanceTargetState.MaxValue);
            CheckEnum(errors, $"{path}.Stage", target.Stage);

            if (target.Flags is null)
            {
                continue;
            }

            if (target.Flags.Count > MaxPersistedCollectionCount)
            {
                errors.Add($"{path}.Flags must contain at most {MaxPersistedCollectionCount} items, was {target.Flags.Count}.");
            }

            for (var index = 0; index < target.Flags.Count; index++)
            {
                if (string.IsNullOrWhiteSpace(target.Flags[index]))
                {
                    errors.Add($"{path}.Flags[{index}] must be a non-empty string.");
                }
            }
        }
    }

    private static void ValidateCardDuel(CardDuelStateRecord duel, List<string> errors)
    {
        ValidateCardList(errors, "CardDuel.Deck", duel.Deck);
        ValidateCardList(errors, "CardDuel.PlayerHand", duel.PlayerHand);
        ValidateCardList(errors, "CardDuel.DealerHand", duel.DealerHand);
        CheckEnum(errors, "CardDuel.Phase", duel.Phase);
        if (duel.Outcome is { } outcome)
        {
            CheckEnum(errors, "CardDuel.Outcome", outcome);
        }

        if (!CheckList(errors, "CardDuel.Events", duel.Events))
        {
            return;
        }

        for (var index = 0; index < duel.Events.Count; index++)
        {
            var @event = duel.Events[index];
            var path = $"CardDuel.Events[{index}]";
            if (@event is null)
            {
                errors.Add($"{path} must not be null.");
                continue;
            }

            CheckAtLeast(errors, $"{path}.Sequence", @event.Sequence, 1);
            CheckRequiredText(errors, $"{path}.Kind", @event.Kind);
            CheckRequiredText(errors, $"{path}.Detail", @event.Detail);
        }
    }

    private static void ValidateCardList(List<string> errors, string path, IReadOnlyList<int> cards)
    {
        if (!CheckList(errors, path, cards))
        {
            return;
        }

        // 牌面值 1..13：CardDuelActivity 构造与内容装载都对牌组做同一约束（CardDuelRules.MaxCardValue）。
        for (var index = 0; index < cards.Count; index++)
        {
            CheckRange(errors, $"{path}[{index}]", cards[index], 1, CardDuelRules.MaxCardValue);
        }
    }

    private static void CheckRequiredText(List<string> errors, string path, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"{path} must be a non-empty string.");
        }
    }

    private static void CheckIdList(List<string> errors, string path, IReadOnlyList<string>? items, bool required)
    {
        if (items is null)
        {
            if (required)
            {
                errors.Add($"{path} must not be null.");
            }

            return;
        }

        if (items.Count > MaxPersistedCollectionCount)
        {
            errors.Add($"{path} must contain at most {MaxPersistedCollectionCount} items, was {items.Count}.");
            return;
        }

        for (var index = 0; index < items.Count; index++)
        {
            if (string.IsNullOrWhiteSpace(items[index]))
            {
                errors.Add($"{path}[{index}] must be a non-empty string.");
            }
        }
    }

    /// <summary>
    /// 返回 false 表示集合为 null（调用方应停止遍历）。超长集合直接报错并返回 false，
    /// 避免继续遍历攻击者构造的超大数组。
    /// </summary>
    private static bool CheckList<T>(List<string> errors, string path, IReadOnlyList<T>? items)
    {
        if (items is null)
        {
            errors.Add($"{path} must not be null.");
            return false;
        }

        if (items.Count > MaxPersistedCollectionCount)
        {
            errors.Add($"{path} must contain at most {MaxPersistedCollectionCount} items, was {items.Count}.");
            return false;
        }

        return true;
    }

    private static void CheckPositionPair(List<string> errors, string xPath, string yPath, int? x, int? y)
    {
        if (x.HasValue == y.HasValue)
        {
            return;
        }

        errors.Add(
            $"{xPath} and {yPath} must both be present or both be null, " +
            $"was X={(x?.ToString() ?? "<null>")}, Y={(y?.ToString() ?? "<null>")}.");
    }

    private static void CheckRange(List<string> errors, string path, long value, long min, long max)
    {
        if (value < min || value > max)
        {
            errors.Add($"{path} must be in [{min}, {max}], was {value}.");
        }
    }

    private static void CheckAtLeast(List<string> errors, string path, long value, long min)
    {
        if (value < min)
        {
            errors.Add($"{path} must be >= {min}, was {value}.");
        }
    }

    private static void CheckEnum<TEnum>(List<string> errors, string path, TEnum value)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            errors.Add($"{path} must be a defined {typeof(TEnum).Name} value, was {(Convert.ToInt64(value))}.");
        }
    }

    private static void CheckTimestampKind(List<string> errors, string path, DateTime value)
    {
        if (value.Kind == ForbiddenTimestampKind)
        {
            errors.Add($"{path} must not be {ForbiddenTimestampKind} (store UTC day as Utc or Unspecified), was {value.Kind}.");
        }
    }
}
