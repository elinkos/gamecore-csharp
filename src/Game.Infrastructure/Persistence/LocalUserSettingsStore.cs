using System.Text.Json;
using Game.Application;
using Game.Core.Serialization;

using Game.Foundation.Hosting.Persistence;

namespace Game.Infrastructure.Persistence;

public sealed class LocalUserSettingsStore
{
	public const string DefaultSettingsPath = "settings.json";

	private readonly IPersistenceStorage _storage;
	private readonly IDiagnosticLogger _logger;
	private readonly string _settingsPath;

	public LocalUserSettingsStore(IUserDirectory userDirectory, IDiagnosticLogger? logger = null, string? logicalPath = null)
		: this(new FileSystemPersistenceStorage(userDirectory), logger, logicalPath)
	{
	}

	private LocalUserSettingsStore(IPersistenceStorage storage, IDiagnosticLogger? logger = null, string? logicalPath = null)
	{
		ArgumentNullException.ThrowIfNull(storage);
		_storage = storage;
		_logger = logger ?? NullDiagnosticLogger.Instance;
		_settingsPath = string.IsNullOrWhiteSpace(logicalPath)
			? DefaultSettingsPath
			: PersistencePath.NormalizeRelativePath(logicalPath, nameof(logicalPath));
	}

	public static LocalUserSettingsStore FromStorage(
		IPersistenceStorage storage,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null) =>
		new(storage, logger ?? NullDiagnosticLogger.Instance, logicalPath);

	public string Save(UserSettingsRecord settings)
	{
		ArgumentNullException.ThrowIfNull(settings);

		var json = JsonSerializer.Serialize(settings, GameInfrastructureJsonContext.PortableDefault.UserSettingsRecord);
		var location = _storage.WriteAllText(_settingsPath, json);
		_logger.Info($"Saved user settings to '{location}'.");
		return location;
	}

	public bool TryLoad(out UserSettingsRecord? settings)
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
			_logger.Warning($"User settings read failed: {location}. {readException?.Message}");
			settings = null;
			return false;
		}

		try
		{
			var loadedSettings = JsonSerializer.Deserialize(json, GameInfrastructureJsonContext.PortableDefault.UserSettingsRecord);
			if (loadedSettings is null)
			{
				_logger.Warning($"User settings could not be deserialized: {location}");
				settings = null;
				return false;
			}

			if (loadedSettings.Version != UserSettingsRecord.CurrentVersion)
			{
				_logger.Warning(
					$"User settings version mismatch: {loadedSettings.Version}, supported {UserSettingsRecord.CurrentVersion}. Falling back to defaults.");
				settings = null;
				return false;
			}

			settings = loadedSettings;
			_logger.Info($"Loaded user settings from '{location}'.");
			return true;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			_logger.Warning($"User settings read failed: {location}. {exception.Message}");
			settings = null;
			return false;
		}
	}

	public UserSettingsRecord LoadOrDefault() =>
		TryLoad(out var settings) && settings is not null
			? settings
			: UserSettingsRecord.Default;

	private string DescribeLocation() => _storage.DescribeLocation(_settingsPath);
}
