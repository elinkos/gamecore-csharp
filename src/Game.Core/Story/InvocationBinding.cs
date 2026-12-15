using System.Reflection;

namespace Game.Core.Story;

internal static class InvocationBinding
{
    public static StoryInvocationDescriptor DescribeMethod(string invocationName, MethodInfo method)
    {
        ValidateMethod(invocationName, method);
        var parameters = method.GetParameters()
            .Where(parameter => parameter.ParameterType != typeof(CancellationToken))
            .Select(parameter =>
            {
                var variadic = parameter.GetCustomAttribute<ParamArrayAttribute>() is not null;
                var type = variadic ? parameter.ParameterType.GetElementType()! : parameter.ParameterType;
                return new StoryInvocationParameterDescriptor(
                    parameter.Name ?? "argument",
                    DescribeType(type),
                    parameter.HasDefaultValue,
                    variadic);
            })
            .ToArray();
        return new StoryInvocationDescriptor(
            invocationName,
            parameters,
            method.DeclaringType?.FullName ?? "unknown",
            method.Name);
    }

    public static void ValidateMethod(string invocationName, MethodInfo method)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(invocationName);
        ArgumentNullException.ThrowIfNull(method);

        var parameters = method.GetParameters();
        var cancellationTokens = 0;
        var sawOptional = false;
        for (var index = 0; index < parameters.Length; index++)
        {
            var parameter = parameters[index];
            if (parameter.ParameterType == typeof(CancellationToken))
            {
                cancellationTokens++;
                continue;
            }

            var isParams = parameter.GetCustomAttribute<ParamArrayAttribute>() is not null;
            if (isParams && index != parameters.Length - 1)
            {
                throw new InvalidOperationException(
                    $"Invocation '{invocationName}' params parameter '{parameter.Name}' must be last.");
            }

            var targetType = isParams
                ? parameter.ParameterType.GetElementType()
                : parameter.ParameterType;
            if (targetType is null || !IsSupportedType(targetType))
            {
                throw new InvalidOperationException(
                    $"Invocation '{invocationName}' parameter '{parameter.Name}' has unsupported type '{parameter.ParameterType.Name}'.");
            }

            if (sawOptional && !parameter.HasDefaultValue && !isParams)
            {
                throw new InvalidOperationException(
                    $"Invocation '{invocationName}' required parameter '{parameter.Name}' cannot follow an optional parameter.");
            }
            sawOptional |= parameter.HasDefaultValue;
        }

        if (cancellationTokens > 1)
        {
            throw new InvalidOperationException($"Invocation '{invocationName}' may declare at most one CancellationToken.");
        }
    }

    public static object?[] BindArguments(
        string invocationName,
        MethodInfo method,
        IReadOnlyList<ExprValue> args,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(invocationName);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(args);

        var parameters = method.GetParameters();
        var values = new object?[parameters.Length];
        var argumentIndex = 0;

        for (var parameterIndex = 0; parameterIndex < parameters.Length; parameterIndex += 1)
        {
            var parameter = parameters[parameterIndex];
            if (parameter.ParameterType == typeof(CancellationToken))
            {
                values[parameterIndex] = cancellationToken;
                continue;
            }

            if (parameter.GetCustomAttribute<ParamArrayAttribute>() is not null)
            {
                values[parameterIndex] = BindParamArray(invocationName, parameter, args, ref argumentIndex);
                continue;
            }

            if (argumentIndex >= args.Count)
            {
                if (parameter.HasDefaultValue)
                {
                    values[parameterIndex] = parameter.DefaultValue;
                    continue;
                }

                throw new InvalidOperationException(
                    $"Invocation '{invocationName}' is missing argument '{parameter.Name ?? parameterIndex.ToString()}'.");
            }

            values[parameterIndex] = ConvertArgument(
                invocationName,
                parameter.ParameterType,
                parameter.Name ?? parameterIndex.ToString(),
                args[argumentIndex],
                argumentIndex);
            argumentIndex += 1;
        }

        if (argumentIndex < args.Count)
        {
            throw new InvalidOperationException($"Invocation '{invocationName}' received too many arguments.");
        }

        return values;
    }

    private static Array BindParamArray(
        string invocationName,
        ParameterInfo parameter,
        IReadOnlyList<ExprValue> args,
        ref int argumentIndex)
    {
        var elementType = parameter.ParameterType.GetElementType()
            ?? throw new InvalidOperationException(
                $"Invocation '{invocationName}' params parameter '{parameter.Name}' must be an array.");
        var remainingCount = args.Count - argumentIndex;
        var parameterName = parameter.Name ?? "argument";
        Array result;
        if (elementType == typeof(string))
        {
            result = BindTypedParamArray(invocationName, parameterName, args, argumentIndex, remainingCount, static (v, ctx) => v.AsString(ctx));
        }
        else if (elementType == typeof(int))
        {
            result = BindTypedParamArray(invocationName, parameterName, args, argumentIndex, remainingCount, static (v, ctx) => v.AsInt32(ctx));
        }
        else if (elementType == typeof(double))
        {
            result = BindTypedParamArray(invocationName, parameterName, args, argumentIndex, remainingCount, static (v, ctx) => v.AsNumber(ctx));
        }
        else if (elementType == typeof(bool))
        {
            result = BindTypedParamArray(invocationName, parameterName, args, argumentIndex, remainingCount, static (v, ctx) => v.AsBoolean(ctx));
        }
        else if (elementType == typeof(ExprValue))
        {
            result = BindTypedParamArray(invocationName, parameterName, args, argumentIndex, remainingCount, static (v, _) => v);
        }
        else
        {
            throw new InvalidOperationException(
                $"Invocation '{invocationName}' parameter '{parameterName}' has unsupported type '{elementType.Name}'.");
        }

        argumentIndex += remainingCount;
        return result;
    }

    private static T[] BindTypedParamArray<T>(
        string invocationName,
        string parameterName,
        IReadOnlyList<ExprValue> args,
        int startIndex,
        int count,
        Func<ExprValue, string, T> converter)
    {
        var array = new T[count];
        var context = $"Invocation '{invocationName}' argument '{parameterName}'";
        for (var index = 0; index < count; index += 1)
        {
            array[index] = converter(args[startIndex + index], context);
        }

        return array;
    }

    private static object ConvertArgument(
        string invocationName,
        Type targetType,
        string parameterName,
        ExprValue value,
        int index)
    {
        var context = $"Invocation '{invocationName}' argument '{parameterName}'";
        if (targetType == typeof(string))
        {
            return value.AsString(context);
        }

        if (targetType == typeof(int))
        {
            return value.AsInt32(context);
        }

        if (targetType == typeof(double))
        {
            return value.AsNumber(context);
        }

        if (targetType == typeof(bool))
        {
            return value.AsBoolean(context);
        }

        if (targetType == typeof(ExprValue))
        {
            return value;
        }

        throw new InvalidOperationException(
            $"Invocation '{invocationName}' parameter '{parameterName}' has unsupported type '{targetType.Name}'.");
    }

    private static bool IsSupportedType(Type type) =>
        type == typeof(string) ||
        type == typeof(int) ||
        type == typeof(double) ||
        type == typeof(bool) ||
        type == typeof(ExprValue);

    private static StoryInvocationParameterType DescribeType(Type type) =>
        type == typeof(string) ? StoryInvocationParameterType.String :
        type == typeof(int) ? StoryInvocationParameterType.Int32 :
        type == typeof(double) ? StoryInvocationParameterType.Number :
        type == typeof(bool) ? StoryInvocationParameterType.Boolean :
        type == typeof(ExprValue) ? StoryInvocationParameterType.Any :
        throw new InvalidOperationException($"Unsupported invocation parameter type '{type.Name}'.");
}
