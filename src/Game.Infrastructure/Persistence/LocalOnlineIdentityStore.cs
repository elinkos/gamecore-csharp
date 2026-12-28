using System.Text.Json;
using Game.Application;
using Game.Core.Serialization;

using Game.Foundation.Hosting.Persistence;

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
			: PersistencePath.NormalizeRelativePath(logicalPath, nameof(logicalPath));
		_logger = logger ?? NullDiagnosticLogger.Instance;
	}

	public static LocalOnlineIdentityStore FromStorage(
		IPersistenceStorage storage,
		IDiagnosticLogger? logger = null,
		string? logicalPath = null) =>
		new(storage, logger, logicalPath);

	private enum IdentityLoadStatus
	{
		Success,
		NotFound,
		Invalid,
		TransientIoExhausted,
	}

	public OnlineIdentityState LoadOrCreate(DateTimeOffset nowUtc)
	{
		var status = TryLoadInternal(out var record, out var ioError);
		if (status == IdentityLoadStatus.TransientIoExhausted)
		{
			throw new IOException(
				$"Unable to read online identity '{DescribeLocation()}' after transient IO retries; refusing to overwrite existing identity.",
				ioError);
		}

		var identity = status == IdentityLoadStatus.Success && record is not null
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

	public bool TryLoad(out OnlineIdentityRecord? identity) =>
		TryLoadInternal(out identity, out _) == IdentityLoadStatus.Success;

	private IdentityLoadStatus TryLoadInternal(out OnlineIdentityRecord? identity, out Exception? ioError)
	{
		var location = DescribeLocation();
		var readStatus = _storage.TryReadAllText(_identityPath, out var json, out var readException);
		if (readStatus == PersistenceReadStatus.NotFound)
		{
			identity = null;
			ioError = null;
			return IdentityLoadStatus.NotFound;
		}

		if (readStatus == PersistenceReadStatus.TransientIoExhausted || json is null)
		{
			_logger.Warning($"Online identity read failed: {location}. {readException?.Message}");
			identity = null;
			ioError = readException;
			return IdentityLoadStatus.TransientIoExhausted;
		}

		try
		{
			var loadedIdentity = JsonSerializer.Deserialize(json, GameInfrastructureJsonContext.PortableDefault.OnlineIdentityRecord);
			if (loadedIdentity is null)
			{
				_logger.Warning($"Online identity could not be deserialized: {location}");
				identity = null;
				ioError = null;
				return IdentityLoadStatus.Invalid;
			}

			if (loadedIdentity.Version != OnlineIdentityRecord.CurrentVersion ||
				!OnlineIdentityState.IsValidGuestId(loadedIdentity.GuestId))
			{
				_logger.Warning(
					$"Online identity is invalid or unsupported. Falling back to a new guest identity. Path: {location}");
				identity = null;
				ioError = null;
				return IdentityLoadStatus.Invalid;
			}

			_logger.Info($"Loaded online identity from '{location}'.");
			identity = loadedIdentity;
			ioError = null;
			return IdentityLoadStatus.Success;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			_logger.Warning($"Online identity read failed: {location}. {exception.Message}");
			identity = null;
			ioError = exception;
			return IdentityLoadStatus.Invalid;
		}
	}

	private string DescribeLocation() => _storage.DescribeLocation(_identityPath);
}
