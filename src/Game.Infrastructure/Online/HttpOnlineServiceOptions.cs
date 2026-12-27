namespace Game.Infrastructure.Online;

public sealed record HttpOnlineServiceOptions(
    bool Enabled,
    string BaseUrl,
    int TimeoutMilliseconds,
    bool FallbackOffline,
    string BattleReportSigningSecret)
{
    public const string DefaultGuestIdHeader = "X-GameCore-Guest-Id";
    public const string DefaultBattleReportSignatureHeader = "X-GameCore-Signature";
    public const string DefaultBattleReportSignatureTimestampHeader = "X-GameCore-Signature-Timestamp";

    public string GuestIdHeader { get; init; } = DefaultGuestIdHeader;
    public string BattleReportSignatureHeader { get; init; } = DefaultBattleReportSignatureHeader;
    public string BattleReportSignatureTimestampHeader { get; init; } = DefaultBattleReportSignatureTimestampHeader;
    public bool RequireHttps { get; init; } = true;

    public static HttpOnlineServiceOptions Disabled { get; } = new(
        Enabled: false,
        BaseUrl: "http://127.0.0.1:8080",
        TimeoutMilliseconds: 3000,
        FallbackOffline: true,
        BattleReportSigningSecret: string.Empty);

    public HttpOnlineServiceOptions Normalize() =>
        this with
        {
            BaseUrl = string.IsNullOrWhiteSpace(BaseUrl)
                ? Disabled.BaseUrl
                : BaseUrl.Trim().TrimEnd('/'),
            TimeoutMilliseconds = Math.Clamp(TimeoutMilliseconds, 500, 30000),
            BattleReportSigningSecret = BattleReportSigningSecret?.Trim() ?? string.Empty,
            GuestIdHeader = string.IsNullOrWhiteSpace(GuestIdHeader)
                ? DefaultGuestIdHeader
                : GuestIdHeader.Trim(),
            BattleReportSignatureHeader = string.IsNullOrWhiteSpace(BattleReportSignatureHeader)
                ? DefaultBattleReportSignatureHeader
                : BattleReportSignatureHeader.Trim(),
            BattleReportSignatureTimestampHeader = string.IsNullOrWhiteSpace(BattleReportSignatureTimestampHeader)
                ? DefaultBattleReportSignatureTimestampHeader
                : BattleReportSignatureTimestampHeader.Trim(),
        };
}
