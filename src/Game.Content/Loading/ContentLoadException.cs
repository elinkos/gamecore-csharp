namespace Game.Content.Loading;

public sealed class ContentLoadException : InvalidOperationException
{
    public ContentLoadException(string code, string message, Exception? innerException = null)
        : base($"[{NormalizeCode(code)}] {message}", innerException)
    {
        Code = NormalizeCode(code);
        Detail = message;
    }

    public string Code { get; }
    public string Detail { get; }

    private static string NormalizeCode(string code) =>
        string.IsNullOrWhiteSpace(code) ? ContentDiagnosticCodes.ValidationFailed : code.Trim();
}

public static class ContentDiagnosticCodes
{
    public const string DeserializeFailed = "content_deserialize_failed";
    public const string ValidationFailed = "content_validation_failed";
    public const string EmptyDefinitionId = "content_empty_definition_id";
    public const string DuplicateDefinitionId = "content_duplicate_definition_id";
    public const string MissingReference = "content_missing_reference";
    public const string DuplicateStorySegment = "content_duplicate_story_segment";
    public const string UnresolvedAffix = "content_unresolved_affix";
    public const string PackageIdentityMismatch = "content_package_identity_mismatch";
    public const string PackageSchemaUnsupported = "content_package_schema_unsupported";
}
