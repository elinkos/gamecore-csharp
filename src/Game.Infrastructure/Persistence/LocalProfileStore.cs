using System.Text.Json;
using Game.Application;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;

using Game.Foundation.Hosting.Persistence;

namespace Game.Infrastructure.Persistence;

public sealed class LocalProfileStore
{
	public const string DefaultProfilePath = "saves/profile.json";

	private readonly IPersistenceStorage _storage;
	private readonly Func<GameProfileRecord> _createProfileRecord;
	private readonly IDiagnosticLogger _logger;
	private readonly string _profilePath;

	public LocalProfileStore(
		IUserDirectory userDirectory,
		Func<GameProfileRecord> createProfileRecord,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null)
		: this(
			new FileSystemPersistenceStorage(userDirectory),
			createProfileRecord,
			logger,
			logicalPath)
	{
	}

	private LocalProfileStore(
		IPersistenceStorage storage,
		Func<GameProfileRecord> createProfileRecord,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null)
	{
		ArgumentNullException.ThrowIfNull(storage);
		ArgumentNullException.ThrowIfNull(createProfileRecord);
		_storage = storage;
		_createProfileRecord = createProfileRecord;
		_logger = logger ?? NullDiagnosticLogger.Instance;
		_profilePath = string.IsNullOrWhiteSpace(logicalPath)
			? DefaultProfilePath
			: PersistencePath.NormalizeRelativePath(logicalPath, nameof(logicalPath));
	}

	public static LocalProfileStore FromStorage(
		IPersistenceStorage storage,
		Func<GameProfileRecord> createProfileRecord,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null) =>
		new(storage, createProfileRecord, logger ?? NullDiagnosticLogger.Instance, logicalPath);

	public string SaveCurrentProfile()
	{
		var json = JsonSerializer.Serialize(_createProfileRecord(), GameCoreJsonContext.PortableDefault.GameProfileRecord);
		var location = _storage.WriteAllText(_profilePath, json);
		_logger.Info($"Saved global profile to '{location}'.");
		return location;
	}

	public bool TryLoad(out GameProfileRecord? profile)
	{
		var location = DescribeLocation();
		var readStatus = _storage.TryReadAllText(_profilePath, out var json, out var readException);
		if (readStatus == PersistenceReadStatus.NotFound)
		{
			profile = null;
			return false;
		}

		if (readStatus == PersistenceReadStatus.TransientIoExhausted || json is null)
		{
			_logger.Warning($"Global profile read failed: {location}. {readException?.Message}");
			profile = null;
			return false;
		}

		try
		{
			var loadedProfile = JsonSerializer.Deserialize(json, GameCoreJsonContext.PortableDefault.GameProfileRecord);
			if (loadedProfile is null)
			{
				_logger.Warning($"Global profile could not be deserialized: {location}");
				profile = null;
				return false;
			}

			if (loadedProfile.Version is < 2 or > GameProfileRecord.CurrentVersion)
			{
				_logger.Warning(
					$"Global profile version mismatch: {loadedProfile.Version}, supported 2..{GameProfileRecord.CurrentVersion}. Falling back to empty profile.");
				profile = null;
				return false;
			}

			_logger.Info($"Loaded global profile from '{location}'.");
			profile = loadedProfile;
			return true;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			_logger.Warning($"Global profile read failed: {location}. {exception.Message}");
			profile = null;
			return false;
		}
	}

	public bool HasProfile() => _storage.Exists(_profilePath);

	public GameProfileRecord LoadOrEmpty() =>
		TryLoad(out var profile) && profile is not null
			? profile
			: GameProfileRecord.Create(new GameProfile());

	private string DescribeLocation() => _storage.DescribeLocation(_profilePath);
}
