using Game.Application;
using Game.Core.Definitions;
using Game.Core.Definitions.Skills;
using Game.Core.Model;
using Game.Core.Model.Character;
using Game.Core.Story;

namespace Game.Tests;

public sealed class StoryPredicateTests
{
    [Fact]
    public async Task GamePredicateBinder_BindsPredicatesFromMultipleTargets()
    {
        var first = new FirstPredicateTarget();
        var second = new SecondPredicateTarget();
        var binder = new GamePredicateBinder(new object[] { first, second });

        var firstFound = binder.TryEvaluate(
            "first",
            [ExprValue.FromString("a")],
            CancellationToken.None,
            out var firstResult);
        var secondFound = binder.TryEvaluate(
            "second",
            [ExprValue.FromString("b")],
            CancellationToken.None,
            out var secondResult);

        Assert.True(firstFound);
        Assert.True(secondFound);
        Assert.True(await firstResult);
        Assert.True(await secondResult);
    }

    [Fact]
    public async Task CharacterAttributePredicates_UseLegacyCharacterThresholdArguments()
    {
        var state = new GameState();
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "主角",
            new Dictionary<StatType, int>
            {
                [StatType.Dingli] = 100,
                [StatType.Wuxing] = 119,
            });
        state.Party.AddMember(TestContentFactory.CreateCharacterInstance("主角", heroDefinition, state.EquipmentInstanceFactory));
        var session = new GameSession(state, TestContentFactory.CreateRepository(characters: [heroDefinition]));
        var evaluator = new StoryConditionEvaluator(session, new ThrowingRuntimeHost());

        Assert.True(await evaluator.EvaluatePredicateAsync(
            "dingli_greater_than",
            [ExprValue.FromString("主角"), ExprValue.FromNumber(100)],
            default));
        Assert.False(await evaluator.EvaluatePredicateAsync(
            "dingli_less_than",
            [ExprValue.FromString("主角"), ExprValue.FromNumber(100)],
            default));
        Assert.False(await evaluator.EvaluatePredicateAsync(
            "wuxing_greater_than",
            [ExprValue.FromString("主角"), ExprValue.FromNumber(120)],
            default));
        Assert.True(await evaluator.EvaluatePredicateAsync(
            "wuxing_less_than",
            [ExprValue.FromString("主角"), ExprValue.FromNumber(120)],
            default));
        Assert.False(await evaluator.EvaluatePredicateAsync(
            "dingli_less_than",
            [ExprValue.FromString("missing"), ExprValue.FromNumber(100)],
            default));
    }

    [Fact]
    public async Task SkillLessThan_UsesLegacyCharacterSkillThresholdArguments()
    {
        var state = new GameState();
        var skill = TestContentFactory.CreateExternalSkill("血刀大法");
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(
            "主角",
            externalSkills: [new InitialExternalSkillEntryDefinition(skill, Level: 9)]);
        state.Party.AddMember(TestContentFactory.CreateCharacterInstance("主角", heroDefinition, state.EquipmentInstanceFactory));
        var session = new GameSession(
            state,
            TestContentFactory.CreateRepository(characters: [heroDefinition], externalSkills: [skill]));
        var evaluator = new StoryConditionEvaluator(session, new ThrowingRuntimeHost());

        Assert.True(await evaluator.EvaluatePredicateAsync(
            "skill_less_than",
            [ExprValue.FromString("主角"), ExprValue.FromString("血刀大法"), ExprValue.FromNumber(10)],
            default));
        Assert.False(await evaluator.EvaluatePredicateAsync(
            "character_skill_less_than",
            [ExprValue.FromString("主角"), ExprValue.FromString("血刀大法"), ExprValue.FromNumber(9)],
            default));
        Assert.True(await evaluator.EvaluatePredicateAsync(
            "skill_less_than",
            [ExprValue.FromString("主角"), ExprValue.FromString("unknown_skill"), ExprValue.FromNumber(10)],
            default));
        Assert.False(await evaluator.EvaluatePredicateAsync(
            "skill_less_than",
            [ExprValue.FromString("missing"), ExprValue.FromString("血刀大法"), ExprValue.FromNumber(10)],
            default));
    }

    [Fact]
    public void MapBeatConditions_UseCanonicalStoryBeatCompletionFlag()
    {
        var state = new GameState();
        var session = new GameSession(state, TestContentFactory.CreateRepository());
        var evaluator = new MapConditionEvaluator(session);

        Assert.True(evaluator.IsSatisfied(new MapEventConditionDefinition
        {
            Type = "beat_not_completed",
            Value = "beat_a",
        }));
        Assert.False(evaluator.IsSatisfied(new MapEventConditionDefinition
        {
            Type = "beat_completed",
            Value = "beat_a",
        }));

        state.Story.SetVariable(StoryBeatStateKeys.CompletedFlag("beat_a"), ExprValue.FromBoolean(true));

        Assert.True(evaluator.IsSatisfied(new MapEventConditionDefinition
        {
            Type = "beat_completed",
            Value = "beat_a",
        }));
        Assert.False(evaluator.IsSatisfied(new MapEventConditionDefinition
        {
            Type = "beat_not_completed",
            Value = "beat_a",
        }));
    }

    [Fact]
    public void StoryConditionEvaluator_DirectRegistrations_MatchEveryGamePredicateAttribute()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var evaluator = new StoryConditionEvaluator(session, new ThrowingRuntimeHost());
        var expected = new GamePredicateBinder(ApplicationPredicateLibrary.Create(session));

        Assert.Equal(expected.Descriptors.Keys.OrderBy(static k => k), evaluator.Descriptors.Keys.OrderBy(static k => k));
        foreach (var (name, expectedDesc) in expected.Descriptors)
        {
            var actualDesc = evaluator.Descriptors[name];
            Assert.Equal(expectedDesc.DeclaringType, actualDesc.DeclaringType);
            Assert.Equal(expectedDesc.MethodName, actualDesc.MethodName);
            Assert.Equal(expectedDesc.Parameters, actualDesc.Parameters);
        }
    }

    private sealed class FirstPredicateTarget
    {
        [GamePredicate("first")]
        private static bool First(string value) => value == "a";
    }

    private sealed class SecondPredicateTarget
    {
        [GamePredicate("second")]
        private static bool Second(string value) => value == "b";
    }

    private sealed class ThrowingRuntimeHost : IRpgStoryHost
    {
        public ValueTask DialogueAsync(DialogueContext dialogue, CancellationToken cancellationToken) =>
            ValueTask.FromException(new InvalidOperationException("Dialogue should not be invoked."));

        public ValueTask<ExprValue> GetVariableAsync(string name, CancellationToken cancellationToken) =>
            ValueTask.FromException<ExprValue>(new InvalidOperationException("Variable fallback should not be invoked."));

        public ValueTask<bool> EvaluatePredicateAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            ValueTask.FromException<bool>(new InvalidOperationException("Predicate fallback should not be invoked."));

        public ValueTask<StoryCommandResult> ExecuteCommandAsync(
            string name,
            IReadOnlyList<ExprValue> args,
            CancellationToken cancellationToken) =>
            ValueTask.FromException<StoryCommandResult>(new InvalidOperationException("Command fallback should not be invoked."));

        public ValueTask<int> ChooseOptionAsync(ChoiceContext choice, CancellationToken cancellationToken) =>
            ValueTask.FromException<int>(new InvalidOperationException("Choice should not be invoked."));

        public ValueTask<BattleResolution> ResolveBattleAsync(BattleContext battle, CancellationToken cancellationToken) =>
            ValueTask.FromException<BattleResolution>(new InvalidOperationException("Battle should not be invoked."));
    }
}


