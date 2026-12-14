namespace Game.Core.Story;

public ref struct StoryInvocationArguments
{
    private readonly string _invocationName;
    private readonly IReadOnlyList<ExprValue> _args;
    private int _index;

    public StoryInvocationArguments(string invocationName, IReadOnlyList<ExprValue> args)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(invocationName);
        ArgumentNullException.ThrowIfNull(args);
        _invocationName = invocationName;
        _args = args;
        _index = 0;
    }

    public string NextString(string parameterName) =>
        ReadRequired(parameterName).AsString(Context(parameterName));

    public string NextOptionalString(string parameterName, string defaultValue) =>
        _index < _args.Count
            ? _args[_index++].AsString(Context(parameterName))
            : defaultValue;

    public string? NextNullableString(string parameterName, string? defaultValue = null) =>
        _index < _args.Count
            ? _args[_index++].AsString(Context(parameterName))
            : defaultValue;

    public int NextInt32(string parameterName) =>
        ReadRequired(parameterName).AsInt32(Context(parameterName));

    public int NextOptionalInt32(string parameterName, int defaultValue) =>
        _index < _args.Count
            ? _args[_index++].AsInt32(Context(parameterName))
            : defaultValue;

    public double NextNumber(string parameterName) =>
        ReadRequired(parameterName).AsNumber(Context(parameterName));

    public double NextOptionalNumber(string parameterName, double defaultValue) =>
        _index < _args.Count
            ? _args[_index++].AsNumber(Context(parameterName))
            : defaultValue;

    public bool NextBoolean(string parameterName) =>
        ReadRequired(parameterName).AsBoolean(Context(parameterName));

    public bool NextOptionalBoolean(string parameterName, bool defaultValue) =>
        _index < _args.Count
            ? _args[_index++].AsBoolean(Context(parameterName))
            : defaultValue;

    public ExprValue NextValue(string parameterName) =>
        ReadRequired(parameterName);

    public ExprValue NextOptionalValue(string parameterName, ExprValue defaultValue) =>
        _index < _args.Count
            ? _args[_index++]
            : defaultValue;

    public string[] RemainingStrings(string parameterName)
    {
        var count = _args.Count - _index;
        if (count <= 0)
        {
            return [];
        }

        var result = new string[count];
        var context = Context(parameterName);
        for (var i = 0; i < count; i += 1)
        {
            result[i] = _args[_index++].AsString(context);
        }

        return result;
    }

    public ExprValue[] RemainingValues()
    {
        var count = _args.Count - _index;
        if (count <= 0)
        {
            return [];
        }

        var result = new ExprValue[count];
        for (var i = 0; i < count; i += 1)
        {
            result[i] = _args[_index++];
        }

        return result;
    }

    public void EnsureConsumed()
    {
        if (_index < _args.Count)
        {
            throw new InvalidOperationException($"Invocation '{_invocationName}' received too many arguments.");
        }
    }

    private ExprValue ReadRequired(string parameterName)
    {
        if (_index >= _args.Count)
        {
            throw new InvalidOperationException(
                $"Invocation '{_invocationName}' is missing argument '{parameterName}'.");
        }

        return _args[_index++];
    }

    private string Context(string parameterName) =>
        $"Invocation '{_invocationName}' argument '{parameterName}'";
}
