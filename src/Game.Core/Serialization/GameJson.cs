using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.Unicode;

namespace Game.Core.Serialization;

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
                0 => GameCoreJsonContext.PortableDefault,
                1 => validResolvers[0],
                _ => JsonTypeInfoResolver.Combine(validResolvers),
            },
        };
    }

    private static JsonSerializerOptions CreateDefaultOptions()
    {
        var options = CreateOptionsWithoutResolver();
        if (JsonSerializer.IsReflectionEnabledByDefault)
        {
            options.Converters.Add(new JsonStringEnumConverter());
            options.TypeInfoResolver = JsonTypeInfoResolver.Combine(
                GameCoreJsonContext.PortableDefault,
                new DefaultJsonTypeInfoResolver());
        }
        else
        {
            options.TypeInfoResolver = GameCoreJsonContext.PortableDefault;
        }

        return options;
    }
}
