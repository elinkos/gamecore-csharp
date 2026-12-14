using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Game.Core.Story;

public sealed class GamePredicateBinder
{
    public delegate ValueTask<bool> PredicateHandler(
        string name,
        IReadOnlyList<ExprValue> args,
        CancellationToken cancellationToken);

    private readonly Dictionary<string, PredicateHandler> _predicates = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StoryInvocationDescriptor> _descriptors = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, StoryInvocationDescriptor> Descriptors => _descriptors;

    public GamePredicateBinder()
    {
    }

    [RequiresUnreferencedCode("Use parameterless GamePredicateBinder() with Register(...) for trim/AOT-compatible binding.")]
    public GamePredicateBinder(object target)
        : this(new[] { target })
    {
    }

    [RequiresUnreferencedCode("Use parameterless GamePredicateBinder() with Register(...) for trim/AOT-compatible binding.")]
    public GamePredicateBinder(IEnumerable<object> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        foreach (var target in targets)
        {
            BindTarget(target);
        }
    }

    public GamePredicateBinder Register(
        string name,
        string declaringType,
        string methodName,
        IReadOnlyList<StoryInvocationParameterDescriptor> parameters,
        PredicateHandler handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(declaringType);
        ArgumentException.ThrowIfNullOrWhiteSpace(methodName);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(handler);

        var descriptor = new StoryInvocationDescriptor(name, parameters, declaringType, methodName);
        if (!_predicates.TryAdd(name, handler))
        {
            throw new InvalidOperationException($"Game predicate '{name}' is registered more than once.");
        }

        _descriptors.Add(name, descriptor);
        return this;
    }

    public GamePredicateBinder Register(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        IReadOnlyList<StoryInvocationParameterDescriptor> parameters,
        PredicateHandler handler)
    {
        ArgumentNullException.ThrowIfNull(names);
        foreach (var name in names)
        {
            Register(name, declaringType, methodName, parameters, handler);
        }

        return this;
    }

    public GamePredicateBinder RegisterZeroArg(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        Func<bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                reader.EnsureConsumed();
                return ValueTask.FromResult(handler());
            });

    public GamePredicateBinder RegisterStringPredicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<string, bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [StoryInvocationParameterDescriptor.Required(paramName, StoryInvocationParameterType.String)],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var value = reader.NextString(paramName);
                reader.EnsureConsumed();
                return ValueTask.FromResult(handler(value));
            });

    public GamePredicateBinder RegisterInt32Predicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<int, bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [StoryInvocationParameterDescriptor.Required(paramName, StoryInvocationParameterType.Int32)],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var value = reader.NextInt32(paramName);
                reader.EnsureConsumed();
                return ValueTask.FromResult(handler(value));
            });

    public GamePredicateBinder RegisterNumberPredicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<double, bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [StoryInvocationParameterDescriptor.Required(paramName, StoryInvocationParameterType.Number)],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var value = reader.NextNumber(paramName);
                reader.EnsureConsumed();
                return ValueTask.FromResult(handler(value));
            });

    public GamePredicateBinder RegisterStringInt32Predicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string param1Name,
        string param2Name,
        Func<string, int, bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [
                StoryInvocationParameterDescriptor.Required(param1Name, StoryInvocationParameterType.String),
                StoryInvocationParameterDescriptor.Required(param2Name, StoryInvocationParameterType.Int32),
            ],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var first = reader.NextString(param1Name);
                var second = reader.NextInt32(param2Name);
                reader.EnsureConsumed();
                return ValueTask.FromResult(handler(first, second));
            });

    public GamePredicateBinder RegisterStringOptionalInt32Predicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string param1Name,
        string param2Name,
        int defaultValue,
        Func<string, int, bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [
                StoryInvocationParameterDescriptor.Required(param1Name, StoryInvocationParameterType.String),
                StoryInvocationParameterDescriptor.OptionalValue(param2Name, StoryInvocationParameterType.Int32),
            ],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var first = reader.NextString(param1Name);
                var second = reader.NextOptionalInt32(param2Name, defaultValue);
                reader.EnsureConsumed();
                return ValueTask.FromResult(handler(first, second));
            });

    public GamePredicateBinder RegisterStringStringPredicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string param1Name,
        string param2Name,
        Func<string, string, bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [
                StoryInvocationParameterDescriptor.Required(param1Name, StoryInvocationParameterType.String),
                StoryInvocationParameterDescriptor.Required(param2Name, StoryInvocationParameterType.String),
            ],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var first = reader.NextString(param1Name);
                var second = reader.NextString(param2Name);
                reader.EnsureConsumed();
                return ValueTask.FromResult(handler(first, second));
            });

    public GamePredicateBinder RegisterStringStringInt32Predicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string param1Name,
        string param2Name,
        string param3Name,
        Func<string, string, int, bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [
                StoryInvocationParameterDescriptor.Required(param1Name, StoryInvocationParameterType.String),
                StoryInvocationParameterDescriptor.Required(param2Name, StoryInvocationParameterType.String),
                StoryInvocationParameterDescriptor.Required(param3Name, StoryInvocationParameterType.Int32),
            ],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var first = reader.NextString(param1Name);
                var second = reader.NextString(param2Name);
                var third = reader.NextInt32(param3Name);
                reader.EnsureConsumed();
                return ValueTask.FromResult(handler(first, second, third));
            });

    public GamePredicateBinder RegisterVariadicStringPredicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<string[], bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [StoryInvocationParameterDescriptor.VariadicValue(paramName, StoryInvocationParameterType.String)],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                var values = reader.RemainingStrings(paramName);
                return ValueTask.FromResult(handler(values));
            });

    public GamePredicateBinder RegisterVariadicAnyPredicate(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<ExprValue[], bool> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [StoryInvocationParameterDescriptor.VariadicValue(paramName, StoryInvocationParameterType.Any)],
            (_, args, _) =>
            {
                var values = args is ExprValue[] array ? array : args.ToArray();
                return ValueTask.FromResult(handler(values));
            });

    [RequiresUnreferencedCode("Use Register(...) for trim/AOT-compatible predicate binding.")]
    public GamePredicateBinder BindTarget(object target)
    {
        ArgumentNullException.ThrowIfNull(target);
        foreach (var method in target.GetType().GetMethods(
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
        {
            foreach (var attribute in method.GetCustomAttributes<GamePredicateAttribute>())
            {
                ValidateReturnType(method);
                foreach (var name in attribute.Names)
                {
                    var capturedMethod = method;
                    var capturedTarget = target;
                    var descriptor = InvocationBinding.DescribeMethod(name, capturedMethod);
                    if (!_predicates.TryAdd(
                        name,
                        (invocationName, args, cancellationToken) =>
                            EvaluateReflected(invocationName, capturedTarget, capturedMethod, args, cancellationToken)))
                    {
                        throw new InvalidOperationException($"Game predicate '{name}' is registered more than once.");
                    }

                    _descriptors.Add(name, descriptor);
                }
            }
        }

        return this;
    }

    public bool TryEvaluate(
        string name,
        IReadOnlyList<ExprValue> args,
        CancellationToken cancellationToken,
        out ValueTask<bool> result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(args);

        if (!_predicates.TryGetValue(name, out var predicate))
        {
            result = default;
            return false;
        }

        result = predicate(name, args, cancellationToken);
        return true;
    }

    private static ValueTask<bool> EvaluateReflected(
        string name,
        object target,
        MethodInfo method,
        IReadOnlyList<ExprValue> args,
        CancellationToken cancellationToken)
    {
        var boundArgs = InvocationBinding.BindArguments(name, method, args, cancellationToken);
        object? rawResult;
        try
        {
            rawResult = method.Invoke(method.IsStatic ? null : target, boundArgs);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }

        return rawResult switch
        {
            bool boolean => ValueTask.FromResult(boolean),
            ValueTask<bool> valueTask => valueTask,
            Task<bool> task => new ValueTask<bool>(task),
            _ => throw new InvalidOperationException(
                $"Game predicate '{name}' returned unsupported type '{rawResult?.GetType().Name ?? "null"}'."),
        };
    }

    private static void ValidateReturnType(MethodInfo method)
    {
        var type = method.ReturnType;
        if (type == typeof(bool) || type == typeof(ValueTask<bool>) || type == typeof(Task<bool>))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Game predicate method '{method.DeclaringType?.FullName}.{method.Name}' has unsupported return type '{type.Name}'.");
    }
}
