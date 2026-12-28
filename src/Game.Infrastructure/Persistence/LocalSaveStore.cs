using System.Linq;
using System.Text.Json;
using Game.Application;
using Game.Foundation.Abstractions;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Serialization;

using Game.Foundation.Hosting.Persistence;

namespace Game.Infrastructure.Persistence;

public enum LocalSaveReadFailureReason
{
	None = 0,
	MissingFile,
	InvalidFormat,
	EnvelopeVersionMismatch,
	SaveVersionMismatch,
	TransientIoExhausted,
}

public sealed class LocalSaveStore
{
	public const int SlotCount = 4;
	public const int AutoSaveSlotIndex = 0;
	private const string SavePathFormat = "saves/save-slot-{0}.json";
	private const string AutoSavePath = "saves/autosave.json";

	/// <summary>读档遇到共享冲突/占用时的最大重试次数（不含首次尝试）。</summary>
	private const int TransientReadMaxRetries = 5;

	/// <summary>读档重试间隔（毫秒）；5 × 15ms 的重试预算上限约 75ms，不阻塞 UI。</summary>
	private const int TransientReadRetryDelayMilliseconds = 15;

	private readonly IPersistenceStorage _storage;
	private readonly Func<SaveGame> _createSave;
	private readonly IDiagnosticLogger _logger;
	private readonly IClock _clock;
	private readonly SaveMigrationChain? _migrationChain;

	/// <summary>
	/// 兼容旧调用方的构造：未注入时钟时使用系统时钟（<see cref="SystemClock.Instance"/>）。
	/// 新装配点应使用带 <see cref="IClock"/> 或 <see cref="FromStorage"/> 的重载，以便测试与宿主控制存档时间戳与存储介质。
	/// </summary>
	public LocalSaveStore(IUserDirectory userDirectory, Func<SaveGame> createSave, IDiagnosticLogger logger)
		: this(new FileSystemPersistenceStorage(userDirectory), createSave, logger, SystemClock.Instance, null)
	{
	}

	public LocalSaveStore(IUserDirectory userDirectory, Func<SaveGame> createSave, IDiagnosticLogger logger, IClock clock)
		: this(new FileSystemPersistenceStorage(userDirectory), createSave, logger, clock, null)
	{
	}

	private LocalSaveStore(
		IPersistenceStorage storage,
		Func<SaveGame> createSave,
		IDiagnosticLogger logger,
		IClock clock,
		SaveMigrationChain? migrationChain)
	{
		ArgumentNullException.ThrowIfNull(storage);
		ArgumentNullException.ThrowIfNull(createSave);
		ArgumentNullException.ThrowIfNull(clock);
		_storage = storage;
		_createSave = createSave;
		_logger = logger ?? NullDiagnosticLogger.Instance;
		_clock = clock;
		_migrationChain = migrationChain;
	}

	public static LocalSaveStore FromStorage(
		IPersistenceStorage storage,
		Func<SaveGame> createSave,
		IDiagnosticLogger? logger = null,
		IClock? clock = null,
		SaveMigrationChain? migrationChain = null) =>
		new(storage, createSave, logger ?? NullDiagnosticLogger.Instance, clock ?? SystemClock.Instance, migrationChain);

	public string SaveCurrentSession(int slotIndex)
	{
		ValidateSlotIndex(slotIndex);
		return SaveCurrentSession(ResolveSavePath(slotIndex), $"slot {slotIndex}");
	}

	public string SaveCurrentSessionToAutoSave() =>
		SaveCurrentSession(AutoSavePath, "autosave");

	private string SaveCurrentSession(string savePath, string logName)
	{
		var envelope = new LocalSaveEnvelope(
			LocalSaveEnvelope.CurrentVersion,
			_createSave(),
			_clock.UtcNow);

		var json = JsonSerializer.Serialize(envelope, GameInfrastructureJsonContext.PortableDefault.LocalSaveEnvelope);
		// 原子写入（在文件系统存储上先写同目录临时文件并 flush 到盘，再替换目标；崩溃不产生截断的目标存档）。
		var location = _storage.WriteAllText(savePath, json);
		_logger.Info($"Saved {logName} to '{location}'.");
		return location;
	}

	public bool TryLoad(int slotIndex, out LocalSaveEnvelope? envelope, out LocalSaveReadFailureReason failureReason)
	{
		var location = DescribeLocation(slotIndex);
		if (!TryReadEnvelope(slotIndex, out envelope, out failureReason))
		{
			return false;
		}

		_logger.Info($"Loaded slot {slotIndex} from '{location}'.");
		return true;
	}

	public bool TryLoadAutoSave(out LocalSaveEnvelope? envelope, out LocalSaveReadFailureReason failureReason)
	{
		var location = DescribeLocation(AutoSavePath);
		if (!TryReadEnvelope(AutoSavePath, out envelope, out failureReason))
		{
			return false;
		}

		_logger.Info($"Loaded autosave from '{location}'.");
		return true;
	}

	public bool DeleteSave(int slotIndex)
	{
		ValidateSlotIndex(slotIndex);
		var savePath = ResolveSavePath(slotIndex);
		var location = DescribeLocation(savePath);
		if (!_storage.Delete(savePath))
		{
			return false;
		}

		_logger.Info($"Deleted slot {slotIndex} at '{location}'.");
		return true;
	}

	public bool HasSave(int slotIndex)
	{
		ValidateSlotIndex(slotIndex);
		return _storage.Exists(ResolveSavePath(slotIndex));
	}

	public IReadOnlyList<LocalSaveSlotSummary> GetSlotSummaries() =>
		Enumerable.Range(1, SlotCount)
			.Select(GetSlotSummary)
			.ToList();

	public LocalSaveSlotSummary GetSlotSummary(int slotIndex)
	{
		ValidateSlotIndex(slotIndex);
		if (!TryReadEnvelope(slotIndex, out var envelope, out var failureReason) || envelope is null)
		{
			return failureReason == LocalSaveReadFailureReason.MissingFile
				? new LocalSaveSlotSummary(slotIndex)
				: new LocalSaveSlotSummary(slotIndex, HasSave: true, FailureReason: failureReason);
		}

		return BuildSummary(slotIndex, envelope);
	}

	public LocalSaveSlotSummary GetAutoSaveSummary()
	{
		if (!TryReadEnvelope(AutoSavePath, out var envelope, out var failureReason) || envelope is null)
		{
			return failureReason == LocalSaveReadFailureReason.MissingFile
				? new LocalSaveSlotSummary(AutoSaveSlotIndex, Title: "自动存档")
				: new LocalSaveSlotSummary(AutoSaveSlotIndex, HasSave: true, Title: "自动存档", FailureReason: failureReason);
		}

		return BuildSummary(AutoSaveSlotIndex, envelope) with
		{
			Title = "自动存档",
		};
	}

	private static LocalSaveSlotSummary BuildSummary(int slotIndex, LocalSaveEnvelope envelope)
	{
		var saveGame = envelope.SaveGame;
		var leaderId = saveGame.Party.MemberIds.FirstOrDefault();
		var leader = leaderId is null
			? saveGame.Characters.FirstOrDefault()
			: saveGame.Characters.FirstOrDefault(character => string.Equals(character.Id, leaderId, StringComparison.Ordinal))
			  ?? saveGame.Characters.FirstOrDefault();

		return new LocalSaveSlotSummary(
			slotIndex,
			HasSave: true,
			LeaderName: leader?.Name,
			LeaderPortrait: leader?.Portrait,
			PartyMemberCount: saveGame.Party.MemberIds.Count,
			Round: saveGame.Adventure.Round,
			Difficulty: saveGame.Adventure.Difficulty,
			Clock: saveGame.Clock,
			CurrentMapId: saveGame.Location.CurrentMapId,
			SavedAtUtc: envelope.SavedAtUtc);
	}

	private static void ValidateSlotIndex(int slotIndex)
	{
		if (slotIndex < 1 || slotIndex > SlotCount)
		{
			throw new ArgumentOutOfRangeException(nameof(slotIndex), slotIndex, $"存档槽必须在 1 到 {SlotCount} 之间。");
		}
	}

	private static string ResolveSavePath(int slotIndex) =>
		string.Format(SavePathFormat, slotIndex);

	private string DescribeLocation(int slotIndex) => DescribeLocation(ResolveSavePath(slotIndex));

	private string DescribeLocation(string savePath) => _storage.DescribeLocation(savePath);

	private bool TryReadEnvelope(int slotIndex, out LocalSaveEnvelope? envelope, out LocalSaveReadFailureReason failureReason)
	{
		ValidateSlotIndex(slotIndex);
		return TryReadEnvelope(ResolveSavePath(slotIndex), out envelope, out failureReason);
	}

	private bool TryReadEnvelope(string savePath, out LocalSaveEnvelope? envelope, out LocalSaveReadFailureReason failureReason)
	{
		var location = DescribeLocation(savePath);

		// 同进程读写协调：写方在 AtomicFileWriter 的换名段持有同一路径的写锁（文件系统存储适配器内）。
		// 读锁只包住「Exists + 读取文本」（含瞬态重试）；JSON 解析在锁外，不把解析开销算进临界区。
		// 跨进程场景（两个游戏实例）仍由下方异常映射兜底：共享冲突重试耗尽 / IO → MissingFile，解析失败 → InvalidFormat。
		var readStatus = _storage.TryReadAllText(
			savePath,
			out var json,
			out var readException,
			TransientReadMaxRetries,
			TransientReadRetryDelayMilliseconds);
		if (readStatus == PersistenceReadStatus.NotFound)
		{
			return Fail(out envelope, out failureReason, LocalSaveReadFailureReason.MissingFile);
		}

		if (readStatus == PersistenceReadStatus.TransientIoExhausted || json is null)
		{
			_logger.Warning(
				$"Save file is unavailable after {TransientReadMaxRetries} transient-read retries: {location}. {readException?.Message}");
			return Fail(out envelope, out failureReason, LocalSaveReadFailureReason.TransientIoExhausted);
		}

		try
		{
			var rawEnvelope = JsonSerializer.Deserialize(json, GameInfrastructureJsonContext.PortableDefault.LocalSaveEnvelope);
			if (rawEnvelope is null)
			{
				_logger.Warning($"Save file could not be deserialized: {location}");
				return Fail(out envelope, out failureReason, LocalSaveReadFailureReason.InvalidFormat);
			}

			if (rawEnvelope.SaveGame is null)
			{
				_logger.Warning($"Save file has no save payload: {location}");
				return Fail(out envelope, out failureReason, LocalSaveReadFailureReason.InvalidFormat);
			}

			if (rawEnvelope.Version is < 1 or > LocalSaveEnvelope.CurrentVersion)
			{
				_logger.Warning(
					$"Save file envelope version mismatch: {rawEnvelope.Version}, supported 1..{LocalSaveEnvelope.CurrentVersion}. Path: {location}");
				return Fail(out envelope, out failureReason, LocalSaveReadFailureReason.EnvelopeVersionMismatch);
			}

			SaveGame upgradedSaveGame;
			try
			{
				upgradedSaveGame = rawEnvelope.SaveGame.UpgradeToCurrent(_migrationChain);
			}
			catch (InvalidOperationException exception)
			{
				_logger.Warning(
					$"Save file save version mismatch: {rawEnvelope.SaveGame.Version}, supported {SaveGame.MinimumMigratableVersion}..{SaveGame.CurrentVersion}. Path: {location}. {exception.Message}");
				return Fail(out envelope, out failureReason, LocalSaveReadFailureReason.SaveVersionMismatch);
			}

			if (upgradedSaveGame.Version != rawEnvelope.SaveGame.Version)
			{
				_logger.Info(
					$"Upgraded save file payload from version {rawEnvelope.SaveGame.Version} to {upgradedSaveGame.Version}. Path: {location}");
			}

			// 语义校验与恢复层共用同一实现：越界数值/未定义枚举/Local 时间戳一律判为
			// 不可加载（InvalidFormat），避免“TryLoad/CanLoad 说能加载、LoadSave 才崩溃”的分叉。
			if (!SaveGameValidation.TryValidate(upgradedSaveGame, out var validationErrors))
			{
				_logger.Warning(
					$"Save file failed semantic validation ({validationErrors.Count} error(s)): {location}. " +
					string.Join(" | ", validationErrors.Take(5)));
				return Fail(out envelope, out failureReason, LocalSaveReadFailureReason.InvalidFormat);
			}

			envelope = rawEnvelope with { SaveGame = upgradedSaveGame };
			failureReason = LocalSaveReadFailureReason.None;
			return true;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException)
		{
			// 只有真正的内容问题（JSON 语法/字段类型/不可支持的类型）才是 InvalidFormat。
			_logger.Warning($"Save file could not be parsed: {location}. {exception.Message}");
			return Fail(out envelope, out failureReason, LocalSaveReadFailureReason.InvalidFormat);
		}
	}

	private static bool Fail(
		out LocalSaveEnvelope? envelope,
		out LocalSaveReadFailureReason failureReason,
		LocalSaveReadFailureReason reason)
	{
		envelope = null;
		failureReason = reason;
		return false;
	}
}

public sealed record LocalSaveSlotSummary(
	int SlotIndex,
	bool HasSave = false,
	string? Title = null,
	string? LeaderName = null,
	string? LeaderPortrait = null,
	int PartyMemberCount = 0,
	int Round = 1,
	GameDifficulty Difficulty = GameDifficulty.Normal,
	ClockRecord? Clock = null,
	string? CurrentMapId = null,
	DateTimeOffset? SavedAtUtc = null,
	LocalSaveReadFailureReason FailureReason = LocalSaveReadFailureReason.None)
{
	public bool CanLoad => HasSave && FailureReason == LocalSaveReadFailureReason.None;
}

public sealed record LocalSaveEnvelope(
	int Version,
	SaveGame SaveGame,
	DateTimeOffset SavedAtUtc)
{
	public const int CurrentVersion = 2;
}
