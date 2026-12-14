using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Story;

namespace Game.Application;

internal sealed class PartyCharacterPredicates
{
    private readonly GameSession _session;

    public PartyCharacterPredicates(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    private GameState State => _session.State;

    [GamePredicate("friendCount")]
    private bool FriendCountAtLeast(int count) => State.Party.Members.Count >= count;

    [GamePredicate("key_in_team")]
    private bool KeyInTeamActive(string characterId) => _session.PartyService.ContainsActiveMemberId(characterId);

    [GamePredicate("key_not_in_team")]
    private bool KeyNotInTeamActive(string characterId) => !_session.PartyService.ContainsActiveMemberId(characterId);

    [GamePredicate("in_team")]
    private bool NameInTeamActive(string characterName) => _session.PartyService.ContainsActiveMemberName(characterName);

    [GamePredicate("not_in_team")]
    private bool NameNotInTeamActive(string characterName) => !_session.PartyService.ContainsActiveMemberName(characterName);

    [GamePredicate("character_level_less_than")]
    private bool CharacterLevelLessThan(string characterIdOrName, int threshold) =>
        TryFindPartyMember(characterIdOrName, out var character) && character.Level < threshold;

    [GamePredicate("level_greater_than")]
    private bool CharacterLevelGreaterThan(string characterIdOrName, int threshold) =>
        TryFindPartyMember(characterIdOrName, out var character) && character.Level >= threshold;

    [GamePredicate("shenfa_greater_than")]
    private bool ShenfaGreaterThan(string characterIdOrName, int threshold) =>
        TryFindPartyMember(characterIdOrName, out var character) &&
        character.GetBaseStat(StatType.Shenfa) >= threshold;

    [GamePredicate("character_skill_less_than", "skill_less_than")]
    private bool CharacterSkillLessThan(string characterIdOrName, string skillId, int threshold)
    {
        if (!TryFindPartyMember(characterIdOrName, out var character))
        {
            return false;
        }

        return GetCharacterSkillLevel(character, skillId) < threshold;
    }

    [GamePredicate("character_skill_more_than", "skill_more_than")]
    private bool CharacterSkillMoreThan(string characterIdOrName, string skillId, int threshold)
    {
        if (!TryFindPartyMember(characterIdOrName, out var character))
        {
            return 0 >= threshold;
        }

        return GetCharacterSkillLevel(character, skillId) >= threshold;
    }

    [GamePredicate("jianfa_less_than")]
    private bool JianfaLessThan(string characterIdOrName, int threshold) =>
        CharacterStatLessThan(characterIdOrName, StatType.Jianfa, threshold);

    [GamePredicate("daofa_less_than")]
    private bool DaofaLessThan(string characterIdOrName, int threshold) =>
        CharacterStatLessThan(characterIdOrName, StatType.Daofa, threshold);

    [GamePredicate("quanzhang_less_than")]
    private bool QuanzhangLessThan(string characterIdOrName, int threshold) =>
        CharacterStatLessThan(characterIdOrName, StatType.Quanzhang, threshold);

    [GamePredicate("qimen_less_than")]
    private bool QimenLessThan(string characterIdOrName, int threshold) =>
        CharacterStatLessThan(characterIdOrName, StatType.Qimen, threshold);

    [GamePredicate("dingli_greater_than")]
    private bool DingliGreaterThan(string characterIdOrName, int threshold) =>
        CharacterStatGreaterThanOrEqual(characterIdOrName, StatType.Dingli, threshold);

    [GamePredicate("dingli_less_than")]
    private bool DingliLessThan(string characterIdOrName, int threshold) =>
        CharacterStatLessThanStrict(characterIdOrName, StatType.Dingli, threshold);

    [GamePredicate("wuxing_greater_than")]
    private bool WuxingGreaterThan(string characterIdOrName, int threshold) =>
        CharacterStatGreaterThanOrEqual(characterIdOrName, StatType.Wuxing, threshold);

    [GamePredicate("wuxing_less_than")]
    private bool WuxingLessThan(string characterIdOrName, int threshold) =>
        CharacterStatLessThanStrict(characterIdOrName, StatType.Wuxing, threshold);

    private bool TryFindPartyMember(string idOrName, out CharacterInstance character)
    {
        foreach (var member in State.Party.Members)
        {
            if (string.Equals(member.Id, idOrName, StringComparison.Ordinal) ||
                string.Equals(member.Name, idOrName, StringComparison.Ordinal) ||
                string.Equals(member.Definition.Name, idOrName, StringComparison.Ordinal))
            {
                character = member;
                return true;
            }
        }

        character = null!;
        return false;
    }

    private static int GetCharacterSkillLevel(CharacterInstance character, string skillId) =>
        character.GetExternalSkillLevel(skillId) ??
        character.GetInternalSkillLevel(skillId) ??
        0;

    private bool CharacterStatLessThan(string characterIdOrName, StatType statType, int threshold)
    {
        if (!TryFindPartyMember(characterIdOrName, out var character))
        {
            return 0 < threshold;
        }

        return character.GetBaseStat(statType) < threshold;
    }

    private bool CharacterStatGreaterThanOrEqual(string characterIdOrName, StatType statType, int threshold) =>
        TryFindPartyMember(characterIdOrName, out var character) &&
        character.GetBaseStat(statType) >= threshold;

    private bool CharacterStatLessThanStrict(string characterIdOrName, StatType statType, int threshold) =>
        TryFindPartyMember(characterIdOrName, out var character) &&
        character.GetBaseStat(statType) < threshold;

    internal void RegisterPredicates(GamePredicateBinder binder)
    {
        var owner = typeof(PartyCharacterPredicates).FullName!;
        binder
            .RegisterInt32Predicate(["friendCount"], owner, nameof(FriendCountAtLeast), "count", FriendCountAtLeast)
            .RegisterStringPredicate(["key_in_team"], owner, nameof(KeyInTeamActive), "characterId", KeyInTeamActive)
            .RegisterStringPredicate(["key_not_in_team"], owner, nameof(KeyNotInTeamActive), "characterId", KeyNotInTeamActive)
            .RegisterStringPredicate(["in_team"], owner, nameof(NameInTeamActive), "characterName", NameInTeamActive)
            .RegisterStringPredicate(["not_in_team"], owner, nameof(NameNotInTeamActive), "characterName", NameNotInTeamActive)
            .RegisterStringInt32Predicate(["character_level_less_than"], owner, nameof(CharacterLevelLessThan), "characterIdOrName", "threshold", CharacterLevelLessThan)
            .RegisterStringInt32Predicate(["level_greater_than"], owner, nameof(CharacterLevelGreaterThan), "characterIdOrName", "threshold", CharacterLevelGreaterThan)
            .RegisterStringInt32Predicate(["shenfa_greater_than"], owner, nameof(ShenfaGreaterThan), "characterIdOrName", "threshold", ShenfaGreaterThan)
            .RegisterStringStringInt32Predicate(["character_skill_less_than", "skill_less_than"], owner, nameof(CharacterSkillLessThan), "characterIdOrName", "skillId", "threshold", CharacterSkillLessThan)
            .RegisterStringStringInt32Predicate(["character_skill_more_than", "skill_more_than"], owner, nameof(CharacterSkillMoreThan), "characterIdOrName", "skillId", "threshold", CharacterSkillMoreThan)
            .RegisterStringInt32Predicate(["jianfa_less_than"], owner, nameof(JianfaLessThan), "characterIdOrName", "threshold", JianfaLessThan)
            .RegisterStringInt32Predicate(["daofa_less_than"], owner, nameof(DaofaLessThan), "characterIdOrName", "threshold", DaofaLessThan)
            .RegisterStringInt32Predicate(["quanzhang_less_than"], owner, nameof(QuanzhangLessThan), "characterIdOrName", "threshold", QuanzhangLessThan)
            .RegisterStringInt32Predicate(["qimen_less_than"], owner, nameof(QimenLessThan), "characterIdOrName", "threshold", QimenLessThan)
            .RegisterStringInt32Predicate(["dingli_greater_than"], owner, nameof(DingliGreaterThan), "characterIdOrName", "threshold", DingliGreaterThan)
            .RegisterStringInt32Predicate(["dingli_less_than"], owner, nameof(DingliLessThan), "characterIdOrName", "threshold", DingliLessThan)
            .RegisterStringInt32Predicate(["wuxing_greater_than"], owner, nameof(WuxingGreaterThan), "characterIdOrName", "threshold", WuxingGreaterThan)
            .RegisterStringInt32Predicate(["wuxing_less_than"], owner, nameof(WuxingLessThan), "characterIdOrName", "threshold", WuxingLessThan);
    }
}
