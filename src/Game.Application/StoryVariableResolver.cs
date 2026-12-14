using Game.Core.Model;
using Game.Core.Story;
using Game.Application.Composition;

namespace Game.Application;

/// <summary>
/// 剧情变量解析。只依赖剧情模块上下文的状态（读档替换状态后读取新状态），
/// 不持有完整 GameSession。
/// </summary>
public sealed class StoryVariableResolver
{
    private readonly StoryModuleContext _context;

    public StoryVariableResolver(StoryModuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    private GameState State => _context.State;
    private AdventureState Adventure => State.Adventure;

    public bool TryGetVariable(string name, out ExprValue value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        switch (name)
        {
            case "money":
            case "silver":
                value = ExprValue.FromNumber(State.Currency.Silver);
                return true;
            case "yuanbao":
            case "gold":
                value = ExprValue.FromNumber(State.Currency.Gold);
                return true;
            case "round":
                value = ExprValue.FromNumber(Adventure.Round);
                return true;
            case "game_mode":
                value = ExprValue.FromString(Adventure.GetModeId());
                return true;
            case "menpai":
                value = ExprValue.FromString(Adventure.SectId ?? string.Empty);
                return true;
            case "daode":
                value = ExprValue.FromNumber(Adventure.Morality);
                return true;
            case "haogan":
                value = ExprValue.FromNumber(Adventure.Favorability);
                return true;
            case "rank":
                value = ExprValue.FromNumber(Adventure.Rank);
                return true;
            case "zhenlong_level":
                value = ExprValue.FromNumber(State.SpecialBattle.ZhenlongqijuLevel + 1);
                return true;
            default:
                value = default;
                return false;
        }
    }
}
