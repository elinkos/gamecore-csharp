using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace StoryDsl;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(StoryCursorSnapshot))]
[JsonSerializable(typeof(StoryCursorFrame))]
[JsonSerializable(typeof(StoryLocation))]
[JsonSerializable(typeof(StoryProgram))]
public partial class StoryDslJsonContext : JsonSerializerContext
{
    public static StoryDslJsonContext PortableDefault { get; } = new(
        new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        });
}
