using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Game.Application;
using Game.Core.Persistence;
using Game.Core.Serialization;
using Game.Infrastructure.Online;

using Game.Foundation.Serialization;

namespace Game.Infrastructure.Persistence;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(UserSettingsRecord))]
[JsonSerializable(typeof(OnlineSettingsRecord))]
[JsonSerializable(typeof(OnlineIdentityRecord))]
[JsonSerializable(typeof(LocalSaveEnvelope))]
[JsonSerializable(typeof(OnlineCapabilities))]
[JsonSerializable(typeof(OnlineContentManifest))]
[JsonSerializable(typeof(OnlineAccountSession))]
[JsonSerializable(typeof(OnlineBattleReportPayload))]
[JsonSerializable(typeof(OnlineBattleReportReceipt))]
[JsonSerializable(typeof(OnlineRewardsResponse))]
[JsonSerializable(typeof(OnlineRewardClaimReceipt))]
[JsonSerializable(typeof(OnlineCloudSavePayload))]
[JsonSerializable(typeof(OnlineCloudSaveMetadata))]
[JsonSerializable(typeof(OnlineCloudSaveDownloadResult))]
[JsonSerializable(typeof(OnlineLeaderboardScoreSubmission))]
[JsonSerializable(typeof(OnlineLeaderboardEntry))]
[JsonSerializable(typeof(OnlineLeaderboardPage))]
[JsonSerializable(typeof(OnlineMailbox))]
[JsonSerializable(typeof(OnlineMailActionResult))]
[JsonSerializable(typeof(OnlineAnnouncementFeed))]
public partial class GameInfrastructureJsonContext : JsonSerializerContext
{
    public static GameInfrastructureJsonContext PortableDefault { get; } =
        new(GameJson.CreateOptionsWithoutResolver());
}

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(HttpOnlineService.OnlineVersionResponse))]
[JsonSerializable(typeof(HttpOnlineService.OnlineCloudSaveListResponse))]
[JsonSerializable(typeof(HttpOnlineService.OnlineErrorResponse))]
internal partial class GameInfrastructureInternalJsonContext : JsonSerializerContext
{
    public static GameInfrastructureInternalJsonContext PortableDefault { get; } =
        new(GameJson.CreateOptionsWithoutResolver());

    internal static JsonTypeInfo<T>? TryGetTypeInfo<T>() =>
        (GameInfrastructureJsonContext.PortableDefault.GetTypeInfo(typeof(T))
         ?? PortableDefault.GetTypeInfo(typeof(T))
         ?? GameCoreJsonContext.PortableDefault.GetTypeInfo(typeof(T))) as JsonTypeInfo<T>;
}
