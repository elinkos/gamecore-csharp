namespace StoryDsl;

public enum StoryDiagnosticSeverity
{
    Warning,
    Error,
}

public sealed record StoryDiagnostic(
    string Code,
    StoryDiagnosticSeverity Severity,
    string Message,
    StoryLocation Location);

public sealed record StoryCompileResult(
    StoryProgram? Program,
    IReadOnlyList<StoryDiagnostic> Diagnostics)
{
    public bool Success => Program is not null && Diagnostics.All(static item => item.Severity != StoryDiagnosticSeverity.Error);

    public StoryProgram RequireProgram()
    {
        if (Success)
        {
            return Program!;
        }

        throw new StoryCompilationException(Diagnostics);
    }
}

public sealed class StoryCompilationException(IReadOnlyList<StoryDiagnostic> diagnostics)
    : Exception(BuildMessage(diagnostics))
{
    public IReadOnlyList<StoryDiagnostic> Diagnostics { get; } = diagnostics;

    private static string BuildMessage(IReadOnlyList<StoryDiagnostic> diagnostics) =>
        "Story compilation failed:" + Environment.NewLine + string.Join(
            Environment.NewLine,
            diagnostics.Select(item => $" - {item.Code} at {item.Location.SourceId}{item.Location.JsonPointer}: {item.Message}"));
}

public sealed class StoryExecutionException : Exception
{
    public StoryExecutionException(string message) : base(message) { }

    public StoryExecutionException(string message, Exception innerException) : base(message, innerException) { }
}

public static class StoryDiagnosticCodes
{
    public const string InvalidJson = "STORY_JSON_INVALID";
    public const string UnsupportedVersion = "STORY_VERSION_UNSUPPORTED";
    public const string UnknownProperty = "STORY_PROPERTY_UNKNOWN";
    public const string DuplicateProperty = "STORY_PROPERTY_DUPLICATE";
    public const string RequiredProperty = "STORY_PROPERTY_REQUIRED";
    public const string InvalidValue = "STORY_VALUE_INVALID";
    public const string DuplicateSegment = "STORY_SEGMENT_DUPLICATE";
    public const string DuplicateStep = "STORY_STEP_DUPLICATE";
    public const string MissingJumpTarget = "STORY_JUMP_TARGET_MISSING";
    public const string UnknownCommand = "STORY_COMMAND_UNKNOWN";
    public const string UnknownPredicate = "STORY_PREDICATE_UNKNOWN";
    public const string ArgumentCount = "STORY_ARGUMENT_COUNT";
    public const string ArgumentType = "STORY_ARGUMENT_TYPE";
    public const string UnknownInteraction = "STORY_INTERACTION_UNKNOWN";
    public const string InteractionOutcome = "STORY_INTERACTION_OUTCOME";
}
