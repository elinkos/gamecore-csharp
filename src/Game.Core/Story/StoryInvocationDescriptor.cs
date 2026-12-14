namespace Game.Core.Story;

public enum StoryInvocationParameterType
{
    String,
    Int32,
    Number,
    Boolean,
    Any,
}

public sealed record StoryInvocationParameterDescriptor(
    string Name,
    StoryInvocationParameterType Type,
    bool Optional,
    bool Variadic)
{
    public static StoryInvocationParameterDescriptor Required(string name, StoryInvocationParameterType type) =>
        new(name, type, Optional: false, Variadic: false);

    public static StoryInvocationParameterDescriptor OptionalValue(string name, StoryInvocationParameterType type) =>
        new(name, type, Optional: true, Variadic: false);

    public static StoryInvocationParameterDescriptor VariadicValue(string name, StoryInvocationParameterType type) =>
        new(name, type, Optional: false, Variadic: true);
}

public sealed record StoryInvocationDescriptor(
    string Name,
    IReadOnlyList<StoryInvocationParameterDescriptor> Parameters,
    string DeclaringType,
    string MethodName);
