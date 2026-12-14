using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Game.Core.Story;

public sealed class StoryCommandBinder
{
    public delegate ValueTask<StoryCommandResult> CommandHandler(
        string name,
        IReadOnlyList<ExprValue> args,
        CancellationToken cancellationToken);

    private readonly Dictionary<string, CommandHandler> _commands = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StoryInvocationDescriptor> _descriptors = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, StoryInvocationDescriptor> Descriptors => _descriptors;

    public StoryCommandBinder()
    {
    }

    [RequiresUnreferencedCode("Use parameterless StoryCommandBinder() with Register(...) for trim/AOT-compatible binding.")]
    public StoryCommandBinder(object target)
        : this(new[] { target })
    {
    }

    [RequiresUnreferencedCode("Use parameterless StoryCommandBinder() with Register(...) for trim/AOT-compatible binding.")]
    public StoryCommandBinder(IEnumerable<object> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        foreach (var target in targets)
        {
            BindTarget(target);
        }
    }

    public StoryCommandBinder Register(
        string name,
        string declaringType,
        string methodName,
        IReadOnlyList<StoryInvocationParameterDescriptor> parameters,
        CommandHandler handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(declaringType);
        ArgumentException.ThrowIfNullOrWhiteSpace(methodName);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(handler);

        var descriptor = new StoryInvocationDescriptor(name, parameters, declaringType, methodName);
        if (!_commands.TryAdd(name, handler))
        {
            throw new InvalidOperationException($"Story command '{name}' is registered more than once.");
        }

        _descriptors.Add(name, descriptor);
        return this;
    }

    public StoryCommandBinder Register(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        IReadOnlyList<StoryInvocationParameterDescriptor> parameters,
        CommandHandler handler)
    {
        ArgumentNullException.ThrowIfNull(names);
        foreach (var name in names)
        {
            Register(name, declaringType, methodName, parameters, handler);
        }

        return this;
    }

    public StoryCommandBinder RegisterUnit(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        Func<ValueTask> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [],
            (name, args, _) =>
            {
                var reader = new StoryInvocationArguments(name, args);
                reader.EnsureConsumed();
                return FromUnitTask(handler());
            });

    public StoryCommandBinder RegisterStringCommand(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<string, ValueTask> handler) =>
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
                return FromUnitTask(handler(value));
            });

    public StoryCommandBinder RegisterInt32Command(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<int, ValueTask> handler) =>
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
                return FromUnitTask(handler(value));
            });

    public StoryCommandBinder RegisterStringInt32Command(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string param1Name,
        string param2Name,
        Func<string, int, ValueTask> handler) =>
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
                return FromUnitTask(handler(first, second));
            });

    public StoryCommandBinder RegisterStringOptionalInt32Command(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string param1Name,
        string param2Name,
        int defaultValue,
        Func<string, int, ValueTask> handler) =>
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
                return FromUnitTask(handler(first, second));
            });

    public StoryCommandBinder RegisterStringStringCommand(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string param1Name,
        string param2Name,
        Func<string, string, ValueTask> handler) =>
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
                return FromUnitTask(handler(first, second));
            });

    public StoryCommandBinder RegisterVariadicUnit(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<ExprValue[], ValueTask> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [StoryInvocationParameterDescriptor.VariadicValue(paramName, StoryInvocationParameterType.Any)],
            (_, args, _) =>
            {
                var values = args is ExprValue[] array ? array : args.ToArray();
                return FromUnitTask(handler(values));
            });

    public StoryCommandBinder RegisterVariadicResultCommand(
        IReadOnlyList<string> names,
        string declaringType,
        string methodName,
        string paramName,
        Func<CancellationToken, ExprValue[], ValueTask<StoryCommandResult>> handler) =>
        Register(
            names,
            declaringType,
            methodName,
            [StoryInvocationParameterDescriptor.VariadicValue(paramName, StoryInvocationParameterType.Any)],
            (_, args, cancellationToken) =>
            {
                var values = args is ExprValue[] array ? array : args.ToArray();
                return handler(cancellationToken, values);
            });

    [RequiresUnreferencedCode("Use Register(...) for trim/AOT-compatible command binding.")]
    public StoryCommandBinder BindTarget(object target)
    {
        ArgumentNullException.ThrowIfNull(target);
        foreach (var method in target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            foreach (var attribute in method.GetCustomAttributes<StoryCommandAttribute>())
            {
                ValidateReturnType(method);
                foreach (var name in attribute.Names)
                {
                    var capturedMethod = method;
                    var capturedTarget = target;
                    var descriptor = InvocationBinding.DescribeMethod(name, capturedMethod);
                    if (!_commands.TryAdd(
                        name,
                        (invocationName, args, cancellationToken) =>
                            ExecuteReflected(invocationName, capturedTarget, capturedMethod, args, cancellationToken)))
                    {
                        throw new InvalidOperationException($"Story command '{name}' is registered more than once.");
                    }

                    _descriptors.Add(name, descriptor);
                }
            }
        }

        return this;
    }

    public static ValueTask<StoryCommandResult> FromUnitTask(ValueTask valueTask)
    {
        if (valueTask.IsCompletedSuccessfully)
        {
            valueTask.GetAwaiter().GetResult();
            return ValueTask.FromResult(StoryCommandResult.None);
        }

        return AwaitVoidValueTaskAsync(valueTask);
    }

    public bool TryExecute(
        string name,
        IReadOnlyList<ExprValue> args,
        CancellationToken cancellationToken,
        out ValueTask<StoryCommandResult> result)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(args);

        if (!_commands.TryGetValue(name, out var command))
        {
            result = default;
            return false;
        }

        result = command(name, args, cancellationToken);
        return true;
    }

    private static ValueTask<StoryCommandResult> ExecuteReflected(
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
            rawResult = method.Invoke(target, boundArgs);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }

        return rawResult switch
        {
            null => new ValueTask<StoryCommandResult>(StoryCommandResult.None),
            StoryCommandResult commandResult => new ValueTask<StoryCommandResult>(commandResult),
            ValueTask<StoryCommandResult> valueTask => valueTask,
            Task<StoryCommandResult> task => new ValueTask<StoryCommandResult>(task),
            ValueTask valueTask => AwaitVoidValueTaskAsync(valueTask),
            Task task => AwaitTaskAsync(task),
            _ => throw new InvalidOperationException(
                $"Story command '{name}' returned unsupported type '{rawResult.GetType().Name}'."),
        };
    }

    private static async ValueTask<StoryCommandResult> AwaitVoidValueTaskAsync(ValueTask valueTask)
    {
        await valueTask;
        return StoryCommandResult.None;
    }

    private static async ValueTask<StoryCommandResult> AwaitTaskAsync(Task task)
    {
        await task;
        return StoryCommandResult.None;
    }

    private static void ValidateReturnType(MethodInfo method)
    {
        var type = method.ReturnType;
        if (type == typeof(void) ||
            type == typeof(StoryCommandResult) ||
            type == typeof(ValueTask<StoryCommandResult>) ||
            type == typeof(Task<StoryCommandResult>) ||
            type == typeof(ValueTask) ||
            type == typeof(Task))
        {
            return;
        }

        throw new InvalidOperationException(
            $"Story command method '{method.DeclaringType?.FullName}.{method.Name}' has unsupported return type '{type.Name}'.");
    }
}
