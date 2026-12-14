namespace Game.Application;

public sealed class SessionEvents
{
    private readonly object _syncRoot = new();
    private readonly Dictionary<Type, List<HandlerRegistration>> _handlersByType = [];
    private readonly List<HandlerRegistration> _allHandlers = [];
    private readonly IDiagnosticLogger _logger;
    private readonly object _deferralGate = new();
    private DeferralScope? _activeDeferral;

    public SessionEvents(IDiagnosticLogger? logger = null)
    {
        _logger = logger ?? NullDiagnosticLogger.Instance;
    }

    public IDisposable Subscribe<TEvent>(Action<TEvent> handler)
        where TEvent : class, ISessionEvent
    {
        ArgumentNullException.ThrowIfNull(handler);

        var registration = new HandlerRegistration(
            handler,
            sessionEvent => handler((TEvent)sessionEvent),
            Isolated: false);
        lock (_syncRoot)
        {
            var eventType = typeof(TEvent);
            if (!_handlersByType.TryGetValue(eventType, out var handlers))
            {
                handlers = [];
                _handlersByType.Add(eventType, handlers);
            }

            handlers.Add(registration);
        }

        return new Subscription(() => Unsubscribe<TEvent>(registration));
    }

    /// <summary>
    /// 订阅 UI 表现通知：该订阅者异常必须被隔离，不能中断同一事件的其他订阅者。
    /// 承载业务副作用的关键订阅必须继续使用 <see cref="Subscribe{TEvent}"/>。
    /// </summary>
    public IDisposable SubscribeIsolated<TEvent>(Action<TEvent> handler)
        where TEvent : class, ISessionEvent
    {
        ArgumentNullException.ThrowIfNull(handler);

        var registration = new HandlerRegistration(
            handler,
            sessionEvent => handler((TEvent)sessionEvent),
            Isolated: true);
        lock (_syncRoot)
        {
            var eventType = typeof(TEvent);
            if (!_handlersByType.TryGetValue(eventType, out var handlers))
            {
                handlers = [];
                _handlersByType.Add(eventType, handlers);
            }

            handlers.Add(registration);
        }

        return new Subscription(() => Unsubscribe<TEvent>(registration));
    }

    public IDisposable SubscribeAll(Action<ISessionEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        var registration = new HandlerRegistration(handler, handler, Isolated: false);
        lock (_syncRoot)
        {
            _allHandlers.Add(registration);
        }

        return new Subscription(() => UnsubscribeAll(registration));
    }

    /// <summary>
    /// 订阅所有事件的 UI 表现通知：该订阅者异常必须被隔离。
    /// </summary>
    public IDisposable SubscribeAllIsolated(Action<ISessionEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        var registration = new HandlerRegistration(handler, handler, Isolated: true);
        lock (_syncRoot)
        {
            _allHandlers.Add(registration);
        }

        return new Subscription(() => UnsubscribeAll(registration));
    }

    public void Publish<TEvent>(TEvent sessionEvent)
        where TEvent : class, ISessionEvent
    {
        ArgumentNullException.ThrowIfNull(sessionEvent);

        if (TryDefer(() => PublishCore(sessionEvent)))
        {
            return;
        }

        PublishCore(sessionEvent);
    }

    /// <summary>
    /// 在业务事务内暂存本调用链的事件通知，直到显式 <see cref="IDeferredNotifications.Commit"/>。
    /// 只允许一个同步 deferral scope：嵌套调用抛 <c>[session_event_deferral_nested]</c>，
    /// 跨线程发布抛 <c>[session_event_deferral_concurrent]</c>。
    /// deferral 只延迟通知、不回滚状态；Commit 中业务订阅者异常会直接抛出，
    /// 此时状态已经提交，调用方不得自动重试。未提交的 deferral 在 Dispose 时丢弃通知。
    /// </summary>
    public IDeferredNotifications DeferNotifications()
    {
        lock (_deferralGate)
        {
            if (_activeDeferral is { } active)
            {
                var token = active.OwnerThreadId == Environment.CurrentManagedThreadId
                    ? "[session_event_deferral_nested]"
                    : "[session_event_deferral_concurrent]";
                throw new InvalidOperationException(
                    $"{token} SessionEvents notification deferral is single-scope and synchronous; " +
                    "nested scopes and cross-thread publishing while a scope is active are not supported.");
            }

            var scope = new DeferralScope(this);
            _activeDeferral = scope;
            return scope;
        }
    }

    private void PublishCore<TEvent>(TEvent sessionEvent)
        where TEvent : class, ISessionEvent
    {
        var (typedHandlers, allHandlers) = SnapshotHandlers(sessionEvent);

        foreach (var handler in typedHandlers)
        {
            InvokeConfigured(handler, sessionEvent);
        }

        foreach (var handler in allHandlers)
        {
            InvokeConfigured(handler, sessionEvent);
        }
    }

    private bool TryDefer(Action publication)
    {
        DeferralScope? scope;
        lock (_deferralGate)
        {
            scope = _activeDeferral;
        }

        if (scope is null)
        {
            return false;
        }

        if (scope.OwnerThreadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException(
                "[session_event_deferral_concurrent] Publish cannot enter an active notification deferral " +
                "from another thread.");
        }

        // 活跃 scope 内绝不能把推迟失败降级为立即发布，否则会产生活跃 deferral 内的提前通知泄漏。
        if (!scope.TryAdd(publication))
        {
            throw new InvalidOperationException(
                "[session_event_deferral_inactive] Publish observed an inactive notification deferral; " +
                "the event was not published early.");
        }

        return true;
    }

    private void ClearActive(DeferralScope scope)
    {
        lock (_deferralGate)
        {
            if (ReferenceEquals(_activeDeferral, scope))
            {
                _activeDeferral = null;
            }
        }
    }

    private sealed class DeferralScope : IDeferredNotifications
    {
        private readonly object _gate = new();
        private readonly SessionEvents _owner;
        private readonly List<Action> _entries = [];
        private bool _committed;
        private bool _disposed;

        public DeferralScope(SessionEvents owner)
        {
            _owner = owner;
            OwnerThreadId = Environment.CurrentManagedThreadId;
        }

        public int OwnerThreadId { get; }

        public void Commit()
        {
            Action[] entries;
            lock (_gate)
            {
                if (_committed || _disposed)
                {
                    return;
                }

                _committed = true;
                entries = [.. _entries];
                _entries.Clear();
            }

            _owner.ClearActive(this);
            foreach (var publication in entries)
            {
                publication();
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_committed || _disposed)
                {
                    return;
                }

                _disposed = true;
                _entries.Clear();
            }

            _owner.ClearActive(this);
        }

        public bool TryAdd(Action publication)
        {
            lock (_gate)
            {
                if (_committed || _disposed)
                {
                    return false;
                }

                _entries.Add(publication);
                return true;
            }
        }
    }

    public interface IDeferredNotifications : IDisposable
    {
        void Commit();
    }

    private (HandlerRegistration[] TypedHandlers, HandlerRegistration[] AllHandlers) SnapshotHandlers(
        ISessionEvent sessionEvent)
    {
        lock (_syncRoot)
        {
            var typedHandlers = _handlersByType.TryGetValue(sessionEvent.GetType(), out var handlers)
                ? handlers.ToArray()
                : [];
            return (typedHandlers, _allHandlers.ToArray());
        }
    }

    private void InvokeConfigured(HandlerRegistration handler, ISessionEvent sessionEvent)
    {
        if (handler.Isolated)
        {
            InvokeIsolated(handler, sessionEvent);
            return;
        }

        handler.Invoke(sessionEvent);
    }

    private void InvokeIsolated(HandlerRegistration handler, ISessionEvent sessionEvent)
    {
        try
        {
            handler.Invoke(sessionEvent);
        }
        catch (Exception exception)
        {
            TryLogSubscriberFailure(handler, sessionEvent, exception);
        }
    }

    private void TryLogSubscriberFailure(
        HandlerRegistration handler,
        ISessionEvent sessionEvent,
        Exception exception)
    {
        try
        {
            _logger.Error(
                $"[session_event_subscriber_failed] {sessionEvent.GetType().Name} subscriber " +
                $"{GetHandlerIdentity(handler)} threw: {exception.Message}",
                exception);
        }
        catch
        {
            // 日志是 best-effort；logger 自身失败不得改变事件投递语义。
        }
    }

    private static string GetHandlerIdentity(HandlerRegistration handler)
    {
        var method = handler.Original.Method;
        return $"{method.DeclaringType?.FullName ?? "<unknown>"}.{method.Name}";
    }

    private void Unsubscribe<TEvent>(HandlerRegistration registration)
        where TEvent : class, ISessionEvent
    {
        lock (_syncRoot)
        {
            var eventType = typeof(TEvent);
            if (!_handlersByType.TryGetValue(eventType, out var handlers))
            {
                return;
            }

            handlers.Remove(registration);
            if (handlers.Count == 0)
            {
                _handlersByType.Remove(eventType);
            }
        }
    }

    private void UnsubscribeAll(HandlerRegistration registration)
    {
        lock (_syncRoot)
        {
            _allHandlers.Remove(registration);
        }
    }

    private sealed record HandlerRegistration(
        Delegate Original,
        Action<ISessionEvent> Invoke,
        bool Isolated);

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        private Action? _unsubscribe = unsubscribe;

        public void Dispose()
        {
            Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
        }
    }
}

public interface ISessionEvent;

public sealed record MapChangedEvent(string MapId) : ISessionEvent;

public sealed record ClockChangedEvent : ISessionEvent;

public sealed record CurrencyChangedEvent : ISessionEvent;

public sealed record AdventureStateChangedEvent : ISessionEvent;

public sealed record RomanceChangedEvent(string TargetId) : ISessionEvent;

public sealed record LifeOriginChangedEvent : ISessionEvent;

public sealed record InventoryChangedEvent : ISessionEvent;

public sealed record ChestChangedEvent : ISessionEvent;

public sealed record ItemAcquiredEvent(
    string ItemId,
    string ItemName,
    int Quantity) : ISessionEvent;

public sealed record ToastRequestedEvent(string Message) : ISessionEvent;

public sealed record PartyChangedEvent : ISessionEvent;

public sealed record CharacterChangedEvent(string CharacterId) : ISessionEvent;

public sealed record CharacterLeveledUpEvent(string CharacterId, int OldLevel, int NewLevel) : ISessionEvent;

public sealed record JournalChangedEvent : ISessionEvent;

public sealed record BattleHistoryChangedEvent : ISessionEvent;

public sealed record OnlineBattleReportQueueChangedEvent : ISessionEvent;

public sealed record OnlineRewardClaimedEvent(
    string RewardId,
    string ActivityId,
    int RewardItemCount) : ISessionEvent;

public sealed record StoryStateChangedEvent : ISessionEvent;

public sealed record SaveLoadedEvent : ISessionEvent;

public sealed record ProfileChangedEvent : ISessionEvent;

public sealed record ProfileLoadedEvent : ISessionEvent;

public sealed record AchievementUnlockedEvent(string AchievementId) : ISessionEvent;

public sealed record DeathPenaltyAppliedEvent(
    string CharacterId,
    bool IsProtected,
    bool HasCultivationLoss) : ISessionEvent;

public sealed record WeaknessStateAppliedEvent(
    string CharacterId,
    double DurationSeconds,
    double StatPenalty) : ISessionEvent;
