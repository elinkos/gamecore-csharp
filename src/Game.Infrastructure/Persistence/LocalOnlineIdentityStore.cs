using System.Text.Json;
using Game.Application;
using Game.Core.Serialization;

namespace Game.Infrastructure.Persistence;

public sealed class LocalOnlineIdentityStore
{
	public const string DefaultIdentityPath = "online-identity.json";

	private readonly IPersistenceStorage _storage;
	private readonly string _identityPath;
	private readonly IDiagnosticLogger _logger;

	public LocalOnlineIdentityStore(
		IUserDirectory userDirectory,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null)
		: this(new FileSystemPersistenceStorage(userDirectory), logger, logicalPath)
	{
	}

	private LocalOnlineIdentityStore(
		IPersistenceStorage storage,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null)
	{
		ArgumentNullException.ThrowIfNull(storage);
		_storage = storage;
		_identityPath = string.IsNullOrWhiteSpace(logicalPath)
			? DefaultIdentityPath
			: logicalPath.Trim();
		_logger = logger ?? NullDiagnosticLogger.Instance;
	}

	public static LocalOnlineIdentityStore FromStorage(
		IPersistenceStorage storage,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null) =>
		new(storage, logger, logicalPath);

	public OnlineIdentityState LoadOrCreate(DateTimeOffset nowUtc)
	{
		var identity = TryLoad(out var record) && record is not null
			? OnlineIdentityState.Restore(record, nowUtc)
			: OnlineIdentityState.CreateNew(nowUtc);

		identity.Touch(nowUtc);
		Save(OnlineIdentityRecord.Create(identity));
		return identity;
	}

	public string Save(OnlineIdentityRecord identity)
	{
		ArgumentNullException.ThrowIfNull(identity);

		var json = JsonSerializer.Serialize(identity, GameInfrastructureJsonContext.PortableDefault.OnlineIdentityRecord);
		var location = _storage.WriteAllText(_identityPath, json);
		_logger.Info($"Saved online identity to '{location}'.");
		return location;
	}

	public bool TryLoad(out OnlineIdentityRecord? identity)
	{
		var location = DescribeLocation();
		var readStatus = _storage.TryReadAllText(_identityPath, out var json, out var readException);
		if (readStatus == PersistenceReadStatus.NotFound)
		{
			identity = null;
			return false;
		}

		if (readStatus == PersistenceReadStatus.TransientIoExhausted || json is null)
		{
			_logger.Warning($"Online identity read failed: {location}. {readException?.Message}");
			identity = null;
			return false;
		}

		try
		{
			var loadedIdentity = JsonSerializer.Deserialize(json, GameInfrastructureJsonContext.PortableDefault.OnlineIdentityRecord);
			if (loadedIdentity is null)
			{
				_logger.Warning($"Online identity could not be deserialized: {location}");
				identity = null;
				return false;
			}

			if (loadedIdentity.Version != OnlineIdentityRecord.CurrentVersion ||
				!OnlineIdentityState.IsValidGuestId(loadedIdentity.GuestId))
			{
				_logger.Warning(
					$"Online identity is invalid or unsupported. Falling back to a new guest identity. Path: {location}");
				identity = null;
				return false;
			}

			_logger.Info($"Loaded online identity from '{location}'.");
			identity = loadedIdentity;
			return true;
		}
		catch (Exception exception)
		{
			_logger.Warning($"Online identity read failed: {location}. {exception.Message}");
			identity = null;
			return false;
		}
	}

	private string DescribeLocation() => _storage.DescribeLocation(_identityPath);
}
