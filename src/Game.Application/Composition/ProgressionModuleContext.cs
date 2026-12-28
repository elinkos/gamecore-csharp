using Game.Foundation.Abstractions;
using Game.Core.Model;

namespace Game.Application.Composition;

/// <summary>
/// 成长模块上下文：状态、配置、成长内容端口与会话事件。
/// 读档替换状态时由 <c>GameSession.ReplaceState</c> 同步更新 State 引用。
/// </summary>
public sealed class ProgressionModuleContext
{
    public ProgressionModuleContext(
        GameState state,
        GameConfig config,
        IProgressionContent content,
        SessionEvents events)
    {
        State = state ?? throw new ArgumentNullException(nameof(state));
        Config = config ?? throw new ArgumentNullException(nameof(config));
        Content = content ?? throw new ArgumentNullException(nameof(content));
        Events = events ?? throw new ArgumentNullException(nameof(events));
    }

    public GameState State { get; private set; }
    public GameConfig Config { get; }
    public IProgressionContent Content { get; }
    public SessionEvents Events { get; }

    internal void ReplaceState(GameState state) => State = state ?? throw new ArgumentNullException(nameof(state));
}
