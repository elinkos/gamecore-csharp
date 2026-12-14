namespace Game.Infrastructure.Persistence;

public sealed record OnlineSettingsRecord(
	int Version,
	bool Enabled,
	string BaseUrl,
	int TimeoutMilliseconds,
	bool FallbackOffline,
	string BattleReportSigningSecret,
	bool? AutoSubmitBattleReports = null)
{
	public const int CurrentVersion = 1;

	public bool IsAutoSubmitBattleReportsEnabled => AutoSubmitBattleReports ?? true;

	public OnlineSettingsRecord Normalize() =>
		this with
		{
			BaseUrl = string.IsNullOrWhiteSpace(BaseUrl)
				? Default.BaseUrl
				: BaseUrl.Trim().TrimEnd('/'),
			TimeoutMilliseconds = Math.Clamp(TimeoutMilliseconds, 500, 30000),
			BattleReportSigningSecret = BattleReportSigningSecret?.Trim() ?? string.Empty,
			AutoSubmitBattleReports = AutoSubmitBattleReports ?? Default.AutoSubmitBattleReports,
		};

	public static OnlineSettingsRecord Default { get; } = new(
		CurrentVersion,
		Enabled: false,
		BaseUrl: "http://127.0.0.1:8080",
		TimeoutMilliseconds: 3000,
		FallbackOffline: true,
		BattleReportSigningSecret: string.Empty,
		AutoSubmitBattleReports: true);
}
