using System.Text.Json;
using Game.Application;
using Game.Core.Serialization;

using Game.Foundation.Hosting.Persistence;

namespace Game.Infrastructure.Persistence;

public sealed class LocalOnlineSettingsStore
{
	public const string DefaultSettingsPath = "online-settings.json";

	private readonly IPersistenceStorage _storage;
	private readonly string _settingsPath;
	private readonly IDiagnosticLogger _logger;

	public LocalOnlineSettingsStore(
		IUserDirectory userDirectory,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null)
		: this(new FileSystemPersistenceStorage(userDirectory), logger, logicalPath)
	{
	}

	private LocalOnlineSettingsStore(
		IPersistenceStorage storage,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null)
	{
		ArgumentNullException.ThrowIfNull(storage);
		_storage = storage;
		_settingsPath = string.IsNullOrWhiteSpace(logicalPath)
			? DefaultSettingsPath
			: PersistencePath.NormalizeRelativePath(logicalPath, nameof(logicalPath));
		_logger = logger ?? NullDiagnosticLogger.Instance;
	}

	public static LocalOnlineSettingsStore FromStorage(
		IPersistenceStorage storage,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null) =>
		new(storage, logger, logicalPath);

	public string Save(OnlineSettingsRecord settings)
	{
		ArgumentNullException.ThrowIfNull(settings);

		settings = settings.Normalize();
		var json = JsonSerializer.Serialize(settings, GameInfrastructureJsonContext.PortableDefault.OnlineSettingsRecord);
		var location = _storage.WriteAllText(_settingsPath, json);
		_logger.Info($"Saved online settings to '{location}'.");
		return location;
	}

	public bool TryLoad(out OnlineSettingsRecord? settings)
	{
		var location = DescribeLocation();
		var readStatus = _storage.TryReadAllText(_settingsPath, out var json, out var readException);
		if (readStatus == PersistenceReadStatus.NotFound)
		{
			settings = null;
			return false;
		}

		if (readStatus == PersistenceReadStatus.TransientIoExhausted || json is null)
		{
			_logger.Warning($"Online settings read failed: {location}. {readException?.Message}");
			settings = null;
			return false;
		}

		try
		{
			var loadedSettings = JsonSerializer.Deserialize(json, GameInfrastructureJsonContext.PortableDefault.OnlineSettingsRecord);
			if (loadedSettings is null)
			{
				_logger.Warning($"Online settings could not be deserialized: {location}");
				settings = null;
				return false;
			}

			if (loadedSettings.Version != OnlineSettingsRecord.CurrentVersion)
			{
				_logger.Warning(
					$"Online settings version mismatch: {loadedSettings.Version}, supported {OnlineSettingsRecord.CurrentVersion}. Falling back to defaults.");
				settings = null;
				return false;
			}

			settings = loadedSettings.Normalize();
			_logger.Info($"Loaded online settings from '{location}'.");
			return true;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			_logger.Warning($"Online settings read failed: {location}. {exception.Message}");
			settings = null;
			return false;
		}
	}

	public OnlineSettingsRecord LoadOrDefault() =>
		TryLoad(out var settings) && settings is not null
			? settings
			: OnlineSettingsRecord.Default;

	private string DescribeLocation() => _storage.DescribeLocation(_settingsPath);
}
