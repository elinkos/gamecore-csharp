using Game.Core.Persistence;

namespace Game.Core.Model;

public sealed class ZhaoyeCampaignState
{
	private readonly HashSet<string> _completedSceneIds = new(StringComparer.Ordinal);

	public int CurrentChapter { get; private set; } = 1;
	public IReadOnlySet<string> CompletedSceneIds => _completedSceneIds;

	public int GuiheCiviliansSaved { get; private set; }
	public int YanGuhongTrust { get; private set; }
	public string? HeyiDebtResolution { get; private set; }
	public bool FirstLampExposed { get; private set; }
	public bool LuCangxingClue { get; private set; }
	public string FirstLampState { get; private set; } = ZhaoyeCampaignValues.LampCarried;

	public string? ArchiveControl { get; private set; }
	public string XieHanzhang { get; private set; } = ZhaoyeCampaignValues.RelationDistant;
	public int ArchivePagesRetained { get; private set; }
	public bool ArchiveSealExposed { get; private set; }
	public bool FirstLampRepaired { get; private set; }
	public string GuXingzhouStance { get; private set; } = ZhaoyeCampaignValues.StanceSupervise;

	public string? LiuSanniangFinance { get; private set; }
	public string? BlackSandAccount { get; private set; }
	public int CorePartnerCount { get; private set; }
	public string StopCloudStatus { get; private set; } = ZhaoyeCampaignValues.StopCloudSecure;
	public string StopCloudSupply { get; private set; } = ZhaoyeCampaignValues.SupplyFull;
	public string LiuSanniangRelation { get; private set; } = ZhaoyeCampaignValues.RelationBusiness;
	public string? YequeAuthoritySeed { get; private set; }
	public int BlackSandClaimants { get; private set; }

	public string SecondLampState { get; private set; } = ZhaoyeCampaignValues.LampUnknown;
	public string SecondLampOwner { get; private set; } = ZhaoyeCampaignValues.LampOwnerNone;
	public string LiuJingtaoRelation { get; private set; } = ZhaoyeCampaignValues.RelationWary;
	public bool LiuJingtaoJoined { get; private set; }
	public int OldFleetLossPercent { get; private set; }
	public int CargoLossPercent { get; private set; }
	public bool LiuMainShipLost { get; private set; }
	public int SouthSeaSupplyReductionPercent { get; private set; }
	public bool CentralizedRuleBias { get; private set; }
	public int LampLossCount { get; private set; }
	public string? RecoveryRoute { get; private set; }
	public int RecoveryCostPercent { get; private set; }
	public int RecoveryInjuries { get; private set; }
	public string PirateHostility { get; private set; } = ZhaoyeCampaignValues.PirateHostilityWary;

	public string NingRoute { get; private set; } = ZhaoyeCampaignValues.NingRouteUndecided;
	public string ThirdLampState { get; private set; } = ZhaoyeCampaignValues.LampUnknown;
	public string ThirdLampOwner { get; private set; } = ZhaoyeCampaignValues.LampOwnerNone;
	public string? TaixuResolution { get; private set; }
	public int ThirdLampLossCount { get; private set; }
	public bool NorthSeaAllianceSeated { get; private set; }

	public static ZhaoyeCampaignState Restore(ZhaoyeCampaignStateRecord? record)
	{
		if (record is null)
		{
			return new ZhaoyeCampaignState();
		}

		var state = new ZhaoyeCampaignState
		{
			CurrentChapter = record.CurrentChapter,
			GuiheCiviliansSaved = record.GuiheCiviliansSaved,
			YanGuhongTrust = record.YanGuhongTrust,
			HeyiDebtResolution = record.HeyiDebtResolution,
			FirstLampExposed = record.FirstLampExposed,
			LuCangxingClue = record.LuCangxingClue,
			FirstLampState = record.FirstLampState,
			ArchiveControl = record.ArchiveControl,
			XieHanzhang = record.XieHanzhang,
			ArchivePagesRetained = record.ArchivePagesRetained,
			ArchiveSealExposed = record.ArchiveSealExposed,
			FirstLampRepaired = record.FirstLampRepaired,
			GuXingzhouStance = record.GuXingzhouStance,
			LiuSanniangFinance = record.LiuSanniangFinance,
			BlackSandAccount = record.BlackSandAccount,
			CorePartnerCount = record.CorePartnerCount,
			StopCloudStatus = record.StopCloudStatus,
			StopCloudSupply = record.StopCloudSupply,
			LiuSanniangRelation = record.LiuSanniangRelation,
			YequeAuthoritySeed = record.YequeAuthoritySeed,
			BlackSandClaimants = record.BlackSandClaimants,
			SecondLampState = record.SecondLampState,
			SecondLampOwner = record.SecondLampOwner,
			LiuJingtaoRelation = record.LiuJingtaoRelation,
			LiuJingtaoJoined = record.LiuJingtaoJoined,
			OldFleetLossPercent = record.OldFleetLossPercent,
			CargoLossPercent = record.CargoLossPercent,
			LiuMainShipLost = record.LiuMainShipLost,
			SouthSeaSupplyReductionPercent = record.SouthSeaSupplyReductionPercent,
			CentralizedRuleBias = record.CentralizedRuleBias,
			LampLossCount = record.LampLossCount,
			RecoveryRoute = record.RecoveryRoute,
			RecoveryCostPercent = record.RecoveryCostPercent,
			RecoveryInjuries = record.RecoveryInjuries,
			PirateHostility = record.PirateHostility,
			NingRoute = record.NingRoute,
			ThirdLampState = record.ThirdLampState,
			ThirdLampOwner = record.ThirdLampOwner,
			TaixuResolution = record.TaixuResolution,
			ThirdLampLossCount = record.ThirdLampLossCount,
			NorthSeaAllianceSeated = record.NorthSeaAllianceSeated,
		};

		state.Validate();
		foreach (var sceneId in record.CompletedSceneIds)
		{
			state.CompleteScene(sceneId);
		}

		return state;
	}

	public void SetCurrentChapter(int chapter)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(chapter, 1);
		CurrentChapter = chapter;
	}

	public void CompleteScene(string sceneId)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);
		_completedSceneIds.Add(sceneId.Trim());
	}

	public bool HasCompletedScene(string sceneId) => _completedSceneIds.Contains(sceneId);

	public void SetChapterOneResult(
		int civiliansSaved,
		int yanGuhongTrust,
		string debtResolution,
		bool firstLampExposed,
		bool luCangxingClue,
		string firstLampState)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(civiliansSaved, 0);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(civiliansSaved, 3);
		ArgumentOutOfRangeException.ThrowIfLessThan(yanGuhongTrust, -1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(yanGuhongTrust, 1);
		EnsureValue(debtResolution, ZhaoyeCampaignValues.DebtResolutions, nameof(debtResolution));
		EnsureValue(firstLampState, ZhaoyeCampaignValues.LampStates, nameof(firstLampState));

		GuiheCiviliansSaved = civiliansSaved;
		YanGuhongTrust = yanGuhongTrust;
		HeyiDebtResolution = debtResolution;
		FirstLampExposed = firstLampExposed;
		LuCangxingClue = luCangxingClue;
		FirstLampState = firstLampState;
	}

	public void SetChapterTwoResult(
		string archiveControl,
		string xieHanzhang,
		int archivePagesRetained,
		bool archiveSealExposed,
		bool firstLampRepaired,
		string guXingzhouStance)
	{
		EnsureValue(archiveControl, ZhaoyeCampaignValues.ArchiveControls, nameof(archiveControl));
		EnsureValue(xieHanzhang, ZhaoyeCampaignValues.XieRelations, nameof(xieHanzhang));
		ArgumentOutOfRangeException.ThrowIfLessThan(archivePagesRetained, 3);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(archivePagesRetained, 5);
		EnsureValue(guXingzhouStance, ZhaoyeCampaignValues.GuStances, nameof(guXingzhouStance));

		ArchiveControl = archiveControl;
		XieHanzhang = xieHanzhang;
		ArchivePagesRetained = archivePagesRetained;
		ArchiveSealExposed = archiveSealExposed;
		FirstLampRepaired = firstLampRepaired;
		GuXingzhouStance = guXingzhouStance;
	}

	public void SetChapterThreeResult(
		string liuSanniangFinance,
		string blackSandAccount,
		int corePartnerCount,
		string stopCloudStatus,
		string stopCloudSupply,
		string liuSanniangRelation,
		string yequeAuthoritySeed,
		int blackSandClaimants)
	{
		EnsureValue(liuSanniangFinance, ZhaoyeCampaignValues.FinanceStates, nameof(liuSanniangFinance));
		EnsureValue(blackSandAccount, ZhaoyeCampaignValues.BlackSandStates, nameof(blackSandAccount));
		ArgumentOutOfRangeException.ThrowIfLessThan(corePartnerCount, 0);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(corePartnerCount, 5);
		EnsureValue(stopCloudStatus, ZhaoyeCampaignValues.StopCloudStates, nameof(stopCloudStatus));
		EnsureValue(stopCloudSupply, ZhaoyeCampaignValues.SupplyStates, nameof(stopCloudSupply));
		EnsureValue(liuSanniangRelation, ZhaoyeCampaignValues.LiuRelations, nameof(liuSanniangRelation));
		EnsureValue(yequeAuthoritySeed, ZhaoyeCampaignValues.AuthoritySeeds, nameof(yequeAuthoritySeed));
		ArgumentOutOfRangeException.ThrowIfLessThan(blackSandClaimants, 0);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(blackSandClaimants, 4);

		LiuSanniangFinance = liuSanniangFinance;
		BlackSandAccount = blackSandAccount;
		CorePartnerCount = corePartnerCount;
		StopCloudStatus = stopCloudStatus;
		StopCloudSupply = stopCloudSupply;
		LiuSanniangRelation = liuSanniangRelation;
		YequeAuthoritySeed = yequeAuthoritySeed;
		BlackSandClaimants = blackSandClaimants;
	}

	public void CommitChapterFourDirect(
		string liuJingtaoRelation,
		bool liuJingtaoJoined,
		int oldFleetLossPercent,
		int cargoLossPercent,
		bool liuMainShipLost,
		int southSeaSupplyReductionPercent,
		bool centralizedRuleBias,
		string pirateHostility)
	{
		SetChapterFourResult(
			ZhaoyeCampaignValues.LampPlaced,
			ZhaoyeCampaignValues.LampOwnerYeque,
			liuJingtaoRelation,
			liuJingtaoJoined,
			oldFleetLossPercent,
			cargoLossPercent,
			liuMainShipLost,
			southSeaSupplyReductionPercent,
			centralizedRuleBias,
			0,
			null,
			0,
			0,
			pirateHostility);
	}

	public void MarkSecondLampLost(
		string liuJingtaoRelation,
		bool liuJingtaoJoined,
		int oldFleetLossPercent,
		int cargoLossPercent,
		int southSeaSupplyReductionPercent,
		bool centralizedRuleBias,
		string pirateHostility)
	{
		SetChapterFourResult(
			ZhaoyeCampaignValues.LampLost,
			ZhaoyeCampaignValues.LampOwnerPirateCourt,
			liuJingtaoRelation,
			liuJingtaoJoined,
			oldFleetLossPercent,
			cargoLossPercent,
			true,
			southSeaSupplyReductionPercent,
			centralizedRuleBias,
			LampLossCount + 1,
			null,
			0,
			0,
			pirateHostility);
	}

	public void CommitChapterFourRecovery(
		string recoveryRoute,
		int recoveryCostPercent,
		int recoveryInjuries,
		string liuJingtaoRelation,
		string pirateHostility)
	{
		if (SecondLampState != ZhaoyeCampaignValues.LampLost || LampLossCount < 1)
		{
			throw new InvalidOperationException("The second lamp can only be recovered after a recorded loss.");
		}

		SetChapterFourResult(
			ZhaoyeCampaignValues.LampPlaced,
			ZhaoyeCampaignValues.LampOwnerYeque,
			liuJingtaoRelation,
			LiuJingtaoJoined,
			OldFleetLossPercent,
			CargoLossPercent,
			LiuMainShipLost,
			SouthSeaSupplyReductionPercent,
			CentralizedRuleBias,
			LampLossCount,
			recoveryRoute,
			recoveryCostPercent,
			recoveryInjuries,
			pirateHostility);
	}

	public void CommitChapterFive(
		string ningRoute,
		string thirdLampState,
		string thirdLampOwner,
		string? taixuResolution,
		int thirdLampLossCount,
		bool northSeaAllianceSeated)
	{
		EnsureValue(ningRoute, ZhaoyeCampaignValues.NingRoutes, nameof(ningRoute));
		EnsureValue(thirdLampState, ZhaoyeCampaignValues.ThirdLampStates, nameof(thirdLampState));
		EnsureValue(thirdLampOwner, ZhaoyeCampaignValues.ThirdLampOwners, nameof(thirdLampOwner));
		EnsureOptionalValue(taixuResolution, ZhaoyeCampaignValues.TaixuResolutions, nameof(taixuResolution));
		ArgumentOutOfRangeException.ThrowIfLessThan(thirdLampLossCount, 0);

		if (thirdLampState == ZhaoyeCampaignValues.LampLost && thirdLampOwner != ZhaoyeCampaignValues.LampOwnerTaixu)
		{
			throw new ArgumentException("A lost third lamp must be held by Taixu.", nameof(thirdLampOwner));
		}

		if (thirdLampState == ZhaoyeCampaignValues.LampPlaced && thirdLampOwner != ZhaoyeCampaignValues.LampOwnerYeque)
		{
			throw new ArgumentException("A placed third lamp must be held by Yeque.", nameof(thirdLampOwner));
		}

		if (thirdLampLossCount < 1 && thirdLampState == ZhaoyeCampaignValues.LampLost)
		{
			throw new ArgumentException("A lost third lamp requires a recorded loss.", nameof(thirdLampLossCount));
		}

		NingRoute = ningRoute;
		ThirdLampState = thirdLampState;
		ThirdLampOwner = thirdLampOwner;
		TaixuResolution = taixuResolution;
		ThirdLampLossCount = thirdLampLossCount;
		NorthSeaAllianceSeated = northSeaAllianceSeated;
	}

	private void SetChapterFourResult(
		string secondLampState,
		string secondLampOwner,
		string liuJingtaoRelation,
		bool liuJingtaoJoined,
		int oldFleetLossPercent,
		int cargoLossPercent,
		bool liuMainShipLost,
		int southSeaSupplyReductionPercent,
		bool centralizedRuleBias,
		int lampLossCount,
		string? recoveryRoute,
		int recoveryCostPercent,
		int recoveryInjuries,
		string pirateHostility)
	{
		EnsureValue(secondLampState, ZhaoyeCampaignValues.SecondLampStates, nameof(secondLampState));
		EnsureValue(secondLampOwner, ZhaoyeCampaignValues.SecondLampOwners, nameof(secondLampOwner));
		EnsureValue(liuJingtaoRelation, ZhaoyeCampaignValues.LiuJingtaoRelations, nameof(liuJingtaoRelation));
		EnsurePercentage(oldFleetLossPercent, nameof(oldFleetLossPercent));
		EnsurePercentage(cargoLossPercent, nameof(cargoLossPercent));
		EnsurePercentage(southSeaSupplyReductionPercent, nameof(southSeaSupplyReductionPercent));
		ArgumentOutOfRangeException.ThrowIfLessThan(lampLossCount, 0);
		EnsureOptionalValue(recoveryRoute, ZhaoyeCampaignValues.RecoveryRoutes, nameof(recoveryRoute));
		EnsurePercentage(recoveryCostPercent, nameof(recoveryCostPercent));
		ArgumentOutOfRangeException.ThrowIfLessThan(recoveryInjuries, 0);
		EnsureValue(pirateHostility, ZhaoyeCampaignValues.PirateHostilityStates, nameof(pirateHostility));

		if (secondLampState == ZhaoyeCampaignValues.LampLost && secondLampOwner != ZhaoyeCampaignValues.LampOwnerPirateCourt)
		{
			throw new ArgumentException("A lost second lamp must be held by the pirate court.", nameof(secondLampOwner));
		}

		if (secondLampState == ZhaoyeCampaignValues.LampPlaced && secondLampOwner != ZhaoyeCampaignValues.LampOwnerYeque)
		{
			throw new ArgumentException("A placed second lamp must be held by Yeque.", nameof(secondLampOwner));
		}

		if (recoveryRoute is not null && lampLossCount < 1)
		{
			throw new ArgumentException("A recovery route requires a recorded lamp loss.", nameof(recoveryRoute));
		}

		SecondLampState = secondLampState;
		SecondLampOwner = secondLampOwner;
		LiuJingtaoRelation = liuJingtaoRelation;
		LiuJingtaoJoined = liuJingtaoJoined;
		OldFleetLossPercent = oldFleetLossPercent;
		CargoLossPercent = cargoLossPercent;
		LiuMainShipLost = liuMainShipLost;
		SouthSeaSupplyReductionPercent = southSeaSupplyReductionPercent;
		CentralizedRuleBias = centralizedRuleBias;
		LampLossCount = lampLossCount;
		RecoveryRoute = recoveryRoute;
		RecoveryCostPercent = recoveryCostPercent;
		RecoveryInjuries = recoveryInjuries;
		PirateHostility = pirateHostility;
	}

	public ZhaoyeCampaignStateRecord ToRecord() => new(
		CurrentChapter,
		_completedSceneIds.Order(StringComparer.Ordinal).ToList(),
		GuiheCiviliansSaved,
		YanGuhongTrust,
		HeyiDebtResolution,
		FirstLampExposed,
		LuCangxingClue,
		FirstLampState,
		ArchiveControl,
		XieHanzhang,
		ArchivePagesRetained,
		ArchiveSealExposed,
		FirstLampRepaired,
		GuXingzhouStance,
		LiuSanniangFinance,
		BlackSandAccount,
		CorePartnerCount,
		StopCloudStatus,
		StopCloudSupply,
		LiuSanniangRelation,
		YequeAuthoritySeed,
		BlackSandClaimants,
		SecondLampState,
		SecondLampOwner,
		LiuJingtaoRelation,
		LiuJingtaoJoined,
		OldFleetLossPercent,
		CargoLossPercent,
		LiuMainShipLost,
		SouthSeaSupplyReductionPercent,
		CentralizedRuleBias,
		LampLossCount,
		RecoveryRoute,
		RecoveryCostPercent,
		RecoveryInjuries,
		PirateHostility,
		NingRoute,
		ThirdLampState,
		ThirdLampOwner,
		TaixuResolution,
		ThirdLampLossCount,
		NorthSeaAllianceSeated);

	private void Validate()
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(CurrentChapter, 1);
		ArgumentOutOfRangeException.ThrowIfLessThan(GuiheCiviliansSaved, 0);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(GuiheCiviliansSaved, 3);
		ArgumentOutOfRangeException.ThrowIfLessThan(YanGuhongTrust, -1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(YanGuhongTrust, 1);
		EnsureOptionalValue(HeyiDebtResolution, ZhaoyeCampaignValues.DebtResolutions, nameof(HeyiDebtResolution));
		EnsureValue(FirstLampState, ZhaoyeCampaignValues.LampStates, nameof(FirstLampState));
		EnsureOptionalValue(ArchiveControl, ZhaoyeCampaignValues.ArchiveControls, nameof(ArchiveControl));
		EnsureValue(XieHanzhang, ZhaoyeCampaignValues.XieRelations, nameof(XieHanzhang));
		EnsureValue(GuXingzhouStance, ZhaoyeCampaignValues.GuStances, nameof(GuXingzhouStance));
		EnsureOptionalValue(LiuSanniangFinance, ZhaoyeCampaignValues.FinanceStates, nameof(LiuSanniangFinance));
		EnsureOptionalValue(BlackSandAccount, ZhaoyeCampaignValues.BlackSandStates, nameof(BlackSandAccount));
		EnsureValue(StopCloudStatus, ZhaoyeCampaignValues.StopCloudStates, nameof(StopCloudStatus));
		EnsureValue(StopCloudSupply, ZhaoyeCampaignValues.SupplyStates, nameof(StopCloudSupply));
		EnsureValue(LiuSanniangRelation, ZhaoyeCampaignValues.LiuRelations, nameof(LiuSanniangRelation));
		EnsureOptionalValue(YequeAuthoritySeed, ZhaoyeCampaignValues.AuthoritySeeds, nameof(YequeAuthoritySeed));
		EnsureValue(SecondLampState, ZhaoyeCampaignValues.SecondLampStates, nameof(SecondLampState));
		EnsureValue(SecondLampOwner, ZhaoyeCampaignValues.SecondLampOwners, nameof(SecondLampOwner));
		EnsureValue(LiuJingtaoRelation, ZhaoyeCampaignValues.LiuJingtaoRelations, nameof(LiuJingtaoRelation));
		EnsurePercentage(OldFleetLossPercent, nameof(OldFleetLossPercent));
		EnsurePercentage(CargoLossPercent, nameof(CargoLossPercent));
		EnsurePercentage(SouthSeaSupplyReductionPercent, nameof(SouthSeaSupplyReductionPercent));
		ArgumentOutOfRangeException.ThrowIfLessThan(LampLossCount, 0);
		EnsureOptionalValue(RecoveryRoute, ZhaoyeCampaignValues.RecoveryRoutes, nameof(RecoveryRoute));
		EnsurePercentage(RecoveryCostPercent, nameof(RecoveryCostPercent));
		ArgumentOutOfRangeException.ThrowIfLessThan(RecoveryInjuries, 0);
		EnsureValue(PirateHostility, ZhaoyeCampaignValues.PirateHostilityStates, nameof(PirateHostility));
		EnsureValue(NingRoute, ZhaoyeCampaignValues.NingRoutes, nameof(NingRoute));
		EnsureValue(ThirdLampState, ZhaoyeCampaignValues.ThirdLampStates, nameof(ThirdLampState));
		EnsureValue(ThirdLampOwner, ZhaoyeCampaignValues.ThirdLampOwners, nameof(ThirdLampOwner));
		EnsureOptionalValue(TaixuResolution, ZhaoyeCampaignValues.TaixuResolutions, nameof(TaixuResolution));
		ArgumentOutOfRangeException.ThrowIfLessThan(ThirdLampLossCount, 0);

		if (SecondLampState == ZhaoyeCampaignValues.LampLost && SecondLampOwner != ZhaoyeCampaignValues.LampOwnerPirateCourt)
		{
			throw new InvalidOperationException("A lost second lamp must be held by the pirate court.");
		}

		if (SecondLampState == ZhaoyeCampaignValues.LampPlaced && SecondLampOwner != ZhaoyeCampaignValues.LampOwnerYeque)
		{
			throw new InvalidOperationException("A placed second lamp must be held by Yeque.");
		}

		if (RecoveryRoute is not null && LampLossCount < 1)
		{
			throw new InvalidOperationException("A recovery route requires a recorded lamp loss.");
		}
	}

	private static void EnsurePercentage(int value, string parameterName)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(value, 0, parameterName);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 100, parameterName);
	}

	private static void EnsureOptionalValue(string? value, IReadOnlySet<string> allowed, string parameterName)
	{
		if (value is not null)
		{
			EnsureValue(value, allowed, parameterName);
		}
	}

	private static void EnsureValue(string value, IReadOnlySet<string> allowed, string parameterName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(value);
		if (!allowed.Contains(value))
		{
			throw new ArgumentOutOfRangeException(parameterName, value, "Unsupported campaign state value.");
		}
	}
}

public static class ZhaoyeCampaignValues
{
	public const string LampCarried = "carried";
	public const string LampPlaced = "placed";
	public const string LampContaminated = "contaminated";
	public const string LampUnknown = "unknown";
	public const string LampLost = "lost";
	public const string LampOwnerNone = "none";
	public const string LampOwnerYeque = "yeque";
	public const string LampOwnerPirateCourt = "pirate_court";
	public const string LampOwnerTaixu = "taixu";
	public const string NingRouteUndecided = "undecided";
	public const string RelationDistant = "distant";
	public const string RelationBusiness = "business";
	public const string RelationWary = "wary";
	public const string StanceSupervise = "supervise";
	public const string StopCloudSecure = "secure";
	public const string SupplyFull = "full";
	public const string PirateHostilityWary = "wary";

	public static IReadOnlySet<string> DebtResolutions { get; } = Set("blood", "proof", "bargain");
	public static IReadOnlySet<string> LampStates { get; } = Set(LampCarried, LampPlaced, LampContaminated);
	public static IReadOnlySet<string> ArchiveControls { get; } = Set("yeque", "shared", "heyi");
	public static IReadOnlySet<string> XieRelations { get; } = Set(RelationDistant, "corroborating", "ally", "broken");
	public static IReadOnlySet<string> GuStances { get; } = Set(StanceSupervise, "corroborate", "reform", "hostile");
	public static IReadOnlySet<string> FinanceStates { get; } = Set("independent", "shared", "threatened");
	public static IReadOnlySet<string> BlackSandStates { get; } = Set("sealed", "acknowledged", "public");
	public static IReadOnlySet<string> StopCloudStates { get; } = Set(StopCloudSecure, "damaged", "relocated");
	public static IReadOnlySet<string> SupplyStates { get; } = Set(SupplyFull, "reduced", "critical");
	public static IReadOnlySet<string> LiuRelations { get; } = Set(RelationBusiness, "cofounder", "intimate", RelationDistant);
	public static IReadOnlySet<string> AuthoritySeeds { get; } = Set("centralized", "shared", "delegated");
	public static IReadOnlySet<string> SecondLampStates { get; } = Set(LampUnknown, LampLost, LampPlaced);
	public static IReadOnlySet<string> SecondLampOwners { get; } = Set(LampOwnerNone, LampOwnerYeque, LampOwnerPirateCourt);
	public static IReadOnlySet<string> LiuJingtaoRelations { get; } = Set(RelationWary, "allied", "trusted");
	public static IReadOnlySet<string> RecoveryRoutes { get; } = Set("immediate_wreck_tide", "trade_cutoff", "sea_league_duel", "tide_prison_assault");
	public static IReadOnlySet<string> PirateHostilityStates { get; } = Set(PirateHostilityWary, "hostile", "entrenched");
	public static IReadOnlySet<string> NingRoutes { get; } = Set(NingRouteUndecided, "alliance", "rival", "enemy");
	public static IReadOnlySet<string> ThirdLampStates { get; } = Set(LampUnknown, LampLost, LampPlaced);
	public static IReadOnlySet<string> ThirdLampOwners { get; } = Set(LampOwnerNone, LampOwnerYeque, LampOwnerTaixu);
	public static IReadOnlySet<string> TaixuResolutions { get; } = Set("support_usurp", "forced_division", "lamp_over_internal");

	private static IReadOnlySet<string> Set(params string[] values) => new HashSet<string>(values, StringComparer.Ordinal);
}
