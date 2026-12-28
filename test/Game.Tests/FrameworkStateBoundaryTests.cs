using Game.Application;
using Game.Core.Model;
using Game.Core.Persistence;

using Game.Foundation.Persistence;

namespace Game.Tests;

public sealed class FrameworkStateBoundaryTests
{
    [Fact]
    public void WorldRuntimeState_OwnsAllLegacyWorldViews()
    {
        var state = new GameState();

        Assert.Same(state.World.Location, state.Location);
        Assert.Same(state.World.MapEventProgress, state.MapEventProgress);
        Assert.Same(state.World.MudSession, state.MudSession);
        Assert.Same(state.World.WorldMap, state.WorldMap);
        Assert.Same(state.World.Interactions, state.WorldInteractions);
        Assert.Same(state.World.Triggers, state.WorldTriggers);
    }

    [Fact]
    public void SaveGame_RestoreState_RoundTripsCanonicalWorldState()
    {
        var repository = TestContentFactory.CreateRepository();
        var state = new GameState();
        state.World.Location.ChangeMap("world_map");
        state.World.MapEventProgress.MarkCompleted("world_map|village|0");
        state.World.MudSession.SetCurrentRoom("crossroad");
        state.World.Interactions.RecordActionExecuted("mud:crossroad|guard", state.Clock, 2);
        state.World.Triggers.Block();

        var restored = SaveGame.Create(state).RestoreState(repository);

        Assert.Equal("world_map", restored.World.Location.CurrentMapId);
        Assert.True(restored.World.MapEventProgress.IsCompleted("world_map|village|0"));
        Assert.Equal("crossroad", restored.World.MudSession.CurrentRoomId);
        Assert.Contains("mud:crossroad|guard", restored.World.Interactions.ActionStates.Keys);
        Assert.True(restored.World.Triggers.IsBlocked);
        Assert.Same(restored.World.Location, restored.Location);
        Assert.Same(restored.World.MudSession, restored.MudSession);
    }

    [Fact]
    public void ReplaceState_UpdatesAllModuleContexts()
    {
        var session = new GameSession(new GameState(), TestContentFactory.CreateRepository());
        var replacement = new GameState();

        session.ReplaceState(replacement);

        Assert.Same(replacement, session.State);
        Assert.Same(replacement, session.BattleContext.State);
        Assert.Same(replacement, session.StoryContext.State);
        Assert.Same(replacement, session.WorldContext.State);
    }

    [Fact]
    public void UpgradeToCurrent_RejectsAnyNonCurrentDevelopmentSave()
    {
        var save = SaveGame.Create(new GameState()) with { Version = SaveGame.CurrentVersion - 1 };

        var error = Assert.Throws<SaveMigrationException>(save.UpgradeToCurrent);

        Assert.Equal(SaveDiagnosticCodes.VersionUnsupported, error.Code);
        Assert.Equal(SaveGame.CurrentVersion - 1, error.FromVersion);
        Assert.Contains("not supported during development", error.Message, StringComparison.Ordinal);
    }
}
