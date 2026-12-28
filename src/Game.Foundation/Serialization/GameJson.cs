using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;

namespace Game.Foundation.Serialization;

public static class GameJson
{
    public static JsonSerializerOptions Default { get; } = CreateDefaultOptions();

    public static JsonSerializerOptions CreateOptionsWithoutResolver() =>
        new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        };

    public static JsonSerializerOptions CreateAotOptions(params IJsonTypeInfoResolver[] resolvers)
    {
        ArgumentNullException.ThrowIfNull(resolvers);
        var validResolvers = resolvers.Where(static r => r is not null).ToArray();
        return new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            TypeInfoResolver = validResolvers.Length switch
            {
                0 => FoundationJsonContext.PortableDefault,
                1 => validResolvers[0],
                _ => JsonTypeInfoResolver.Combine(validResolvers),
            },
        };
    }

    [UnconditionalSuppressMessage(
        "Trimming",
        "IL2026:Members annotated with RequiresUnreferencedCodeAttribute require dynamic access otherwise can break functionality when trimming application code",
        Justification = "Reflection fallback is strictly guarded by JsonSerializer.IsReflectionEnabledByDefault; AOT/trimmed hosts use CreateAotOptions or source-generated contexts.")]
    [UnconditionalSuppressMessage(
        "AOT",
        "IL3050:Calling members annotated with 'RequiresDynamicCodeAttribute' may break functionality when AOT compiling.",
        Justification = "Reflection fallback is strictly guarded by JsonSerializer.IsReflectionEnabledByDefault; AOT hosts use CreateAotOptions or source-generated contexts.")]
    private static JsonSerializerOptions CreateDefaultOptions()
    {
        var options = CreateOptionsWithoutResolver();
        if (JsonSerializer.IsReflectionEnabledByDefault)
        {
            options.Converters.Add(new JsonStringEnumConverter());
            options.TypeInfoResolver = JsonTypeInfoResolver.Combine(
                FoundationJsonContext.PortableDefault,
                new DefaultJsonTypeInfoResolver());
        }
        else
        {
            options.TypeInfoResolver = FoundationJsonContext.PortableDefault;
        }

        return options;
    }
}
