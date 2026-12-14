using Game.Core.Story;

namespace Game.Application;

public static class StoryHostCommandContract
{
    private static readonly IReadOnlyDictionary<string, StoryInvocationDescriptor> Commands =
        new Dictionary<string, StoryInvocationDescriptor>(StringComparer.Ordinal)
        {
            ["animation"] = Fixed("animation", StoryInvocationParameterType.String, StoryInvocationParameterType.String),
            ["background"] = Fixed("background", StoryInvocationParameterType.String),
            ["battle"] = Fixed("battle", StoryInvocationParameterType.String),
            ["effect"] = Fixed("effect", StoryInvocationParameterType.String),
            ["gamefin"] = OptionalMarker("gamefin"),
            ["gameover"] = OptionalMarker("gameover"),
            ["head"] = Fixed("head", StoryInvocationParameterType.String),
            ["input_name"] = RequiredAndOptional("input_name", StoryInvocationParameterType.String, StoryInvocationParameterType.String),
            ["mainmenu"] = Fixed("mainmenu"),
            ["map"] = Fixed("map", StoryInvocationParameterType.String),
            ["music"] = Variadic("music", StoryInvocationParameterType.String),
            ["nextzhoumu"] = OptionalMarker("nextzhoumu"),
            ["restart"] = OptionalMarker("restart"),
            ["roll_stats"] = Optional("roll_stats", StoryInvocationParameterType.String),
            ["select_head"] = Fixed("select_head", StoryInvocationParameterType.String),
            ["select_menpai"] = Fixed("select_menpai"),
            ["select_sect"] = Fixed("select_sect"),
            ["select_talent"] = Optional("select_talent", StoryInvocationParameterType.String),
            ["set_map"] = Fixed("set_map", StoryInvocationParameterType.String),
            ["shake"] = Optional("shake", StoryInvocationParameterType.Number, StoryInvocationParameterType.Number),
            ["shop"] = Fixed("shop", StoryInvocationParameterType.String),
            ["suggest"] = Fixed("suggest", StoryInvocationParameterType.String),
            ["toast"] = Fixed("toast", StoryInvocationParameterType.String),
            ["tutorial"] = Fixed("tutorial", StoryInvocationParameterType.String),
        };

    public static IReadOnlyDictionary<string, StoryInvocationDescriptor> GetCommands() => Commands;

    private static StoryInvocationDescriptor Fixed(
        string name,
        params StoryInvocationParameterType[] parameterTypes) =>
        new(
            name,
            parameterTypes.Select((type, index) =>
                new StoryInvocationParameterDescriptor($"argument{index + 1}", type, false, false)).ToArray(),
            nameof(StoryHostCommandContract),
            name);

    private static StoryInvocationDescriptor Variadic(
        string name,
        StoryInvocationParameterType type = StoryInvocationParameterType.Any) =>
        new(
            name,
            [new StoryInvocationParameterDescriptor("arguments", type, false, true)],
            nameof(StoryHostCommandContract),
            name);

    private static StoryInvocationDescriptor Optional(
        string name,
        params StoryInvocationParameterType[] parameterTypes) =>
        new(
            name,
            parameterTypes.Select((type, index) =>
                new StoryInvocationParameterDescriptor($"argument{index + 1}", type, true, false)).ToArray(),
            nameof(StoryHostCommandContract),
            name);

    private static StoryInvocationDescriptor RequiredAndOptional(
        string name,
        StoryInvocationParameterType required,
        StoryInvocationParameterType optional) =>
        new(
            name,
            [
                new StoryInvocationParameterDescriptor("argument1", required, false, false),
                new StoryInvocationParameterDescriptor("argument2", optional, true, false),
            ],
            nameof(StoryHostCommandContract),
            name);

    private static StoryInvocationDescriptor OptionalMarker(string name) =>
        new(
            name,
            [new StoryInvocationParameterDescriptor("legacyMarker", StoryInvocationParameterType.String, true, false)],
            nameof(StoryHostCommandContract),
            name);
}
