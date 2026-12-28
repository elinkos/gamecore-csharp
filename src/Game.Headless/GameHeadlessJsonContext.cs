using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Game.Core.Model;
using Game.Core.Serialization;

using Game.Foundation.Serialization;

namespace Game.Headless;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(HeadlessSmokeConfig))]
[JsonSerializable(typeof(GameConfig))]
[JsonSerializable(typeof(SmokeResult))]
[JsonSerializable(typeof(CardDuelPackageSmokeResult))]
[JsonSerializable(typeof(HeadlessContentToolingExport))]
internal partial class GameHeadlessJsonContext : JsonSerializerContext
{
    public static GameHeadlessJsonContext PortableDefault { get; } =
        new(GameJson.CreateOptionsWithoutResolver());

    public static GameHeadlessJsonContext OutputIndentedCamelCase { get; } =
        new(new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            WriteIndented = true,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        });
}
