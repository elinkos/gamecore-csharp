using Game.Application;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;
using System.Text.Json;

using Game.Foundation.Serialization;

namespace Game.Tests.Persistence;

/// <summary>
/// 本地存储层测试的共享夹具：隔离临时目录、带两名角色的真实 <see cref="GameSession"/>、
/// 捕获日志的 <see cref="IDiagnosticLogger"/> 替身。全部零 Godot 依赖。
/// </summary>
internal static class PersistenceTestSupport
{
    public const string HeroName = "李逍遥";
    public const string HeroPortrait = "portrait/hero.png";
    public const string CompanionName = "赵灵儿";
    public const string CompanionPortrait = "portrait/companion.png";

    /// <summary>在系统临时目录下新建一个本用例专属的根目录（xunit 每用例新建实例，并行安全）。</summary>
    public static string CreateTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "iml-persistence-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    /// <summary>
    /// 构造一个带两名队伍成员的真实会话：<c>silver</c> 银两、<c>round</c> 回合、
    /// Hard 难度、地图 <c>sample_map</c>，用于制造两个彼此不同的存档。
    /// </summary>
    public static GameSession CreateSession(int silver, int round, bool withCompanion = true)
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition("hero", portrait: HeroPortrait);
        var companionDefinition = TestContentFactory.CreateCharacterDefinition("companion", portrait: CompanionPortrait);
        var repository = TestContentFactory.CreateRepository(
            characters: withCompanion
                ? [heroDefinition, companionDefinition]
                : [heroDefinition]);
        var state = new GameState();
        state.Adventure.SetWorldviewId("xianwu");
        var hero = TestContentFactory.CreateCharacterInstance("hero", heroDefinition, state.EquipmentInstanceFactory);
        hero.Name = HeroName;
        hero.Portrait = HeroPortrait;
        state.Party.AddMember(hero);
        if (withCompanion)
        {
            var companion = TestContentFactory.CreateCharacterInstance(
                "companion", companionDefinition, state.EquipmentInstanceFactory);
            companion.Name = CompanionName;
            companion.Portrait = CompanionPortrait;
            state.Party.AddMember(companion);
        }

        state.Currency.AddSilver(silver);
        state.Adventure.SetRound(round);
        state.Adventure.SetDifficulty(GameDifficulty.Hard);
        state.Location.ChangeMap("sample_map");
        return new GameSession(state, repository);
    }

    /// <summary>典型存档 A：银两 120、回合 3、两名成员。</summary>
    public static SaveGame CreateTypicalSave() => CreateSession(120, 3).SaveGameService.CreateSave();

    /// <summary>典型存档 B：银两 987654、回合 42、仅队长一人——与 A 在每个断言字段上都不同。</summary>
    public static SaveGame CreateDifferentSave() =>
        CreateSession(987_654, 42, withCompanion: false).SaveGameService.CreateSave();

    public static string SerializeSave(SaveGame saveGame) =>
        JsonSerializer.Serialize(saveGame, GameJson.Default);

    /// <summary>递归收集 <paramref name="root"/> 下所有 AtomicFileWriter 临时残留（*.tmp-*）。</summary>
    public static IReadOnlyList<string> FindTempResidue(string root) =>
        Directory.Exists(root)
            ? Directory.GetFiles(root, "*.tmp-*", SearchOption.AllDirectories)
            : [];

    public static void DeleteTempRoot(string root)
    {
        try
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响测试结论（Windows 句柄释放时序）。
        }
        catch (UnauthorizedAccessException)
        {
            // 同上。
        }
    }
}

/// <summary>线程安全的日志捕获替身：记录每条日志的级别与消息，供日志行为与脱敏断言使用。</summary>
internal sealed class CapturingLogger : IDiagnosticLogger
{
    private readonly object _gate = new();
    private readonly List<(DiagnosticLogLevel Level, string Message)> _entries = [];

    public void Log(DiagnosticLogLevel level, string message, Exception? exception = null)
    {
        lock (_gate)
        {
            _entries.Add((level, message));
        }
    }

    public IReadOnlyList<(DiagnosticLogLevel Level, string Message)> Entries
    {
        get
        {
            lock (_gate)
            {
                return _entries.ToList();
            }
        }
    }

    public IReadOnlyList<string> Messages => Entries.Select(static entry => entry.Message).ToList();

    public int CountAt(DiagnosticLogLevel level) => Entries.Count(entry => entry.Level == level);
}
