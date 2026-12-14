using Game.Core.Model;
using Game.Core.Story;

namespace Game.Application;

internal sealed class StoryZhaoyeCampaignCommands
{
	private readonly GameSession _session;

	public StoryZhaoyeCampaignCommands(GameSession session)
	{
		ArgumentNullException.ThrowIfNull(session);
		_session = session;
	}

	[StoryCommand("zyty_complete_scene")]
	private ValueTask CompleteSceneAsync(string sceneId)
	{
		_session.State.ZhaoyeCampaign.CompleteScene(sceneId);
		_session.State.Story.SetVariable(sceneId, ExprValue.FromBoolean(true));
		return ValueTask.CompletedTask;
	}

	[StoryCommand("zyty_set_chapter")]
	private ValueTask SetChapterAsync(int chapter)
	{
		_session.State.ZhaoyeCampaign.SetCurrentChapter(chapter);
		_session.State.Story.SetVariable("zyty.current_chapter", ExprValue.FromNumber(chapter));
		return ValueTask.CompletedTask;
	}

	[StoryCommand("zyty_commit_c01")]
	private ValueTask CommitChapterOneAsync(
		int civiliansSaved,
		int yanGuhongTrust,
		string debtResolution,
		bool firstLampExposed,
		bool luCangxingClue,
		string firstLampState)
	{
		var campaign = _session.State.ZhaoyeCampaign;
		campaign.SetChapterOneResult(
			civiliansSaved,
			yanGuhongTrust,
			debtResolution,
			firstLampExposed,
			luCangxingClue,
			firstLampState);
		campaign.CompleteScene("zyty.c01.stop_cloud_placement");
		campaign.SetCurrentChapter(2);
		ProjectChapterOne(campaign);
		return ValueTask.CompletedTask;
	}

	[StoryCommand("zyty_commit_c02")]
	private ValueTask CommitChapterTwoAsync(
		string archiveControl,
		string xieHanzhang,
		int archivePagesRetained,
		bool archiveSealExposed,
		bool firstLampRepaired,
		string guXingzhouStance)
	{
		var campaign = _session.State.ZhaoyeCampaign;
		campaign.SetChapterTwoResult(
			archiveControl,
			xieHanzhang,
			archivePagesRetained,
			archiveSealExposed,
			firstLampRepaired,
			guXingzhouStance);
		campaign.CompleteScene("zyty.c02.archive_vault");
		campaign.SetCurrentChapter(3);
		ProjectChapterTwo(campaign);
		return ValueTask.CompletedTask;
	}

	[StoryCommand("zyty_commit_c03")]
	private ValueTask CommitChapterThreeAsync(
		string liuSanniangFinance,
		string blackSandAccount,
		int corePartnerCount,
		string stopCloudStatus,
		string stopCloudSupply,
		string liuSanniangRelation,
		string yequeAuthoritySeed,
		int blackSandClaimants)
	{
		var campaign = _session.State.ZhaoyeCampaign;
		campaign.SetChapterThreeResult(
			liuSanniangFinance,
			blackSandAccount,
			corePartnerCount,
			stopCloudStatus,
			stopCloudSupply,
			liuSanniangRelation,
			yequeAuthoritySeed,
			blackSandClaimants);
		campaign.CompleteScene("zyty.c03.stop_cloud_defense");
		campaign.SetCurrentChapter(4);
		ProjectChapterThree(campaign);
		return ValueTask.CompletedTask;
	}

	[StoryCommand("zyty_commit_c04_direct")]
	private ValueTask CommitChapterFourDirectAsync(
		string liuJingtaoRelation,
		bool liuJingtaoJoined,
		int oldFleetLossPercent,
		int cargoLossPercent,
		bool liuMainShipLost,
		int southSeaSupplyReductionPercent,
		bool centralizedRuleBias,
		string pirateHostility)
	{
		var campaign = _session.State.ZhaoyeCampaign;
		campaign.CommitChapterFourDirect(
			liuJingtaoRelation,
			liuJingtaoJoined,
			oldFleetLossPercent,
			cargoLossPercent,
			liuMainShipLost,
			southSeaSupplyReductionPercent,
			centralizedRuleBias,
			pirateHostility);
		campaign.CompleteScene("zyty.c04.south_sea");
		campaign.SetCurrentChapter(5);
		ProjectChapterFour(campaign);
		return ValueTask.CompletedTask;
	}

	[StoryCommand("zyty_mark_c04_lamp_lost")]
	private ValueTask MarkChapterFourLampLostAsync(
		string liuJingtaoRelation,
		bool liuJingtaoJoined,
		int oldFleetLossPercent,
		int cargoLossPercent,
		int southSeaSupplyReductionPercent,
		bool centralizedRuleBias,
		string pirateHostility)
	{
		var campaign = _session.State.ZhaoyeCampaign;
		campaign.MarkSecondLampLost(
			liuJingtaoRelation,
			liuJingtaoJoined,
			oldFleetLossPercent,
			cargoLossPercent,
			southSeaSupplyReductionPercent,
			centralizedRuleBias,
			pirateHostility);
		campaign.CompleteScene("zyty.c04.south_sea");
		ProjectChapterFour(campaign);
		return ValueTask.CompletedTask;
	}

	[StoryCommand("zyty_commit_c04_recovery")]
	private ValueTask CommitChapterFourRecoveryAsync(
		string recoveryRoute,
		int recoveryCostPercent,
		int recoveryInjuries,
		string liuJingtaoRelation,
		string pirateHostility)
	{
		var campaign = _session.State.ZhaoyeCampaign;
		campaign.CommitChapterFourRecovery(
			recoveryRoute,
			recoveryCostPercent,
			recoveryInjuries,
			liuJingtaoRelation,
			pirateHostility);
		campaign.CompleteScene("zyty.c04.tide_recovery");
		campaign.SetCurrentChapter(5);
		ProjectChapterFour(campaign);
		return ValueTask.CompletedTask;
	}

	[StoryCommand("zyty_commit_c05")]
	private ValueTask CommitChapterFiveAsync(
		string ningRoute,
		string thirdLampState,
		string thirdLampOwner,
		string taixuResolution,
		int thirdLampLossCount,
		bool northSeaAllianceSeated)
	{
		var campaign = _session.State.ZhaoyeCampaign;
		campaign.CommitChapterFive(
			ningRoute,
			thirdLampState,
			thirdLampOwner,
			taixuResolution,
			thirdLampLossCount,
			northSeaAllianceSeated);
		campaign.CompleteScene("zyty.c05.red_silk");
		campaign.SetCurrentChapter(6);
		ProjectChapterFive(campaign);
		return ValueTask.CompletedTask;
	}

	private void ProjectChapterOne(ZhaoyeCampaignState campaign)
	{
		Set("zyty.current_chapter", campaign.CurrentChapter);
		Set("zyty.c01.stop_cloud_placement", true);
		Set("zyty.c01.guihe_civilians_saved", campaign.GuiheCiviliansSaved);
		Set("zyty.c01.yan_guhong_trust", campaign.YanGuhongTrust);
		Set("zyty.c01.heyi_debt_resolution", campaign.HeyiDebtResolution!);
		Set("zyty.c01.first_lamp_exposed", campaign.FirstLampExposed);
		Set("zyty.c01.lu_cangxing_clue", campaign.LuCangxingClue);
		Set("zyty.lamp.1.state", campaign.FirstLampState);
	}

	private void ProjectChapterTwo(ZhaoyeCampaignState campaign)
	{
		Set("zyty.current_chapter", campaign.CurrentChapter);
		Set("zyty.c02.archive_vault", true);
		Set("zyty.c02.archive_control", campaign.ArchiveControl!);
		Set("zyty.c02.xie_hanzhang", campaign.XieHanzhang);
		Set("zyty.c02.archive_pages_retained", campaign.ArchivePagesRetained);
		Set("zyty.c02.archive_seal_exposed", campaign.ArchiveSealExposed);
		Set("zyty.c02.first_lamp_repaired", campaign.FirstLampRepaired);
		Set("zyty.c02.gu_xingzhou_stance", campaign.GuXingzhouStance);
	}

	private void ProjectChapterThree(ZhaoyeCampaignState campaign)
	{
		Set("zyty.current_chapter", campaign.CurrentChapter);
		Set("zyty.c03.stop_cloud_defense", true);
		Set("zyty.c03.liu_sanniang_finance", campaign.LiuSanniangFinance!);
		Set("zyty.c03.black_sand_account", campaign.BlackSandAccount!);
		Set("zyty.c03.core_partner_count", campaign.CorePartnerCount);
		Set("zyty.c03.stop_cloud_status", campaign.StopCloudStatus);
		Set("zyty.c03.stop_cloud_supply", campaign.StopCloudSupply);
		Set("zyty.c03.liu_sanniang_relation", campaign.LiuSanniangRelation);
		Set("zyty.c03.yeque_authority_seed", campaign.YequeAuthoritySeed!);
		Set("zyty.c03.black_sand_claimants", campaign.BlackSandClaimants);
	}

	private void ProjectChapterFour(ZhaoyeCampaignState campaign)
	{
		Set("zyty.current_chapter", campaign.CurrentChapter);
		Set("zyty.c04.south_sea", campaign.HasCompletedScene("zyty.c04.south_sea"));
		Set("zyty.c04.tide_recovery", campaign.HasCompletedScene("zyty.c04.tide_recovery"));
		Set("zyty.lamp.2.state", campaign.SecondLampState);
		Set("zyty.lamp.2.owner", campaign.SecondLampOwner);
		Set("zyty.c04.liu_jingtao_relation", campaign.LiuJingtaoRelation);
		Set("zyty.c04.liu_jingtao_joined", campaign.LiuJingtaoJoined);
		Set("zyty.c04.old_fleet_loss_percent", campaign.OldFleetLossPercent);
		Set("zyty.c04.cargo_loss_percent", campaign.CargoLossPercent);
		Set("zyty.c04.liu_main_ship_lost", campaign.LiuMainShipLost);
		Set("zyty.c04.south_sea_supply_reduction_percent", campaign.SouthSeaSupplyReductionPercent);
		Set("zyty.c04.centralized_rule_bias", campaign.CentralizedRuleBias);
		Set("zyty.c04.lamp_loss_count", campaign.LampLossCount);
		Set("zyty.c04.recovery_route", campaign.RecoveryRoute ?? string.Empty);
		Set("zyty.c04.recovery_cost_percent", campaign.RecoveryCostPercent);
		Set("zyty.c04.recovery_injuries", campaign.RecoveryInjuries);
		Set("zyty.c04.pirate_hostility", campaign.PirateHostility);
	}

	private void ProjectChapterFive(ZhaoyeCampaignState campaign)
	{
		Set("zyty.current_chapter", campaign.CurrentChapter);
		Set("zyty.c05.red_silk", campaign.HasCompletedScene("zyty.c05.red_silk"));
		Set("zyty.lamp.3.state", campaign.ThirdLampState);
		Set("zyty.lamp.3.owner", campaign.ThirdLampOwner);
		Set("zyty.c05.ning_route", campaign.NingRoute);
		Set("zyty.c05.taixu_resolution", campaign.TaixuResolution ?? string.Empty);
		Set("zyty.c05.third_lamp_loss_count", campaign.ThirdLampLossCount);
		Set("zyty.c05.north_sea_alliance_seated", campaign.NorthSeaAllianceSeated);
	}

	private void Set(string name, bool value) =>
		_session.State.Story.SetVariable(name, ExprValue.FromBoolean(value));

	private void Set(string name, int value) =>
		_session.State.Story.SetVariable(name, ExprValue.FromNumber(value));

	private void Set(string name, string value) =>
		_session.State.Story.SetVariable(name, ExprValue.FromString(value));

	internal void RegisterCommands(StoryCommandBinder binder)
	{
		var owner = typeof(StoryZhaoyeCampaignCommands).FullName!;
		binder
			.RegisterStringCommand(["zyty_complete_scene"], owner, nameof(CompleteSceneAsync), "sceneId", CompleteSceneAsync)
			.RegisterInt32Command(["zyty_set_chapter"], owner, nameof(SetChapterAsync), "chapter", SetChapterAsync)
			.Register(
				"zyty_commit_c01",
				owner,
				nameof(CommitChapterOneAsync),
				[
					StoryInvocationParameterDescriptor.Required("civiliansSaved", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("yanGuhongTrust", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("debtResolution", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("firstLampExposed", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("luCangxingClue", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("firstLampState", StoryInvocationParameterType.String),
				],
				(name, args, _) =>
				{
					var reader = new StoryInvocationArguments(name, args);
					var civiliansSaved = reader.NextInt32("civiliansSaved");
					var yanGuhongTrust = reader.NextInt32("yanGuhongTrust");
					var debtResolution = reader.NextString("debtResolution");
					var firstLampExposed = reader.NextBoolean("firstLampExposed");
					var luCangxingClue = reader.NextBoolean("luCangxingClue");
					var firstLampState = reader.NextString("firstLampState");
					reader.EnsureConsumed();
					return StoryCommandBinder.FromUnitTask(CommitChapterOneAsync(
						civiliansSaved,
						yanGuhongTrust,
						debtResolution,
						firstLampExposed,
						luCangxingClue,
						firstLampState));
				})
			.Register(
				"zyty_commit_c02",
				owner,
				nameof(CommitChapterTwoAsync),
				[
					StoryInvocationParameterDescriptor.Required("archiveControl", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("xieHanzhang", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("archivePagesRetained", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("archiveSealExposed", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("firstLampRepaired", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("guXingzhouStance", StoryInvocationParameterType.String),
				],
				(name, args, _) =>
				{
					var reader = new StoryInvocationArguments(name, args);
					var archiveControl = reader.NextString("archiveControl");
					var xieHanzhang = reader.NextString("xieHanzhang");
					var archivePagesRetained = reader.NextInt32("archivePagesRetained");
					var archiveSealExposed = reader.NextBoolean("archiveSealExposed");
					var firstLampRepaired = reader.NextBoolean("firstLampRepaired");
					var guXingzhouStance = reader.NextString("guXingzhouStance");
					reader.EnsureConsumed();
					return StoryCommandBinder.FromUnitTask(CommitChapterTwoAsync(
						archiveControl,
						xieHanzhang,
						archivePagesRetained,
						archiveSealExposed,
						firstLampRepaired,
						guXingzhouStance));
				})
			.Register(
				"zyty_commit_c03",
				owner,
				nameof(CommitChapterThreeAsync),
				[
					StoryInvocationParameterDescriptor.Required("liuSanniangFinance", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("blackSandAccount", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("corePartnerCount", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("stopCloudStatus", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("stopCloudSupply", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("liuSanniangRelation", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("yequeAuthoritySeed", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("blackSandClaimants", StoryInvocationParameterType.Int32),
				],
				(name, args, _) =>
				{
					var reader = new StoryInvocationArguments(name, args);
					var liuSanniangFinance = reader.NextString("liuSanniangFinance");
					var blackSandAccount = reader.NextString("blackSandAccount");
					var corePartnerCount = reader.NextInt32("corePartnerCount");
					var stopCloudStatus = reader.NextString("stopCloudStatus");
					var stopCloudSupply = reader.NextString("stopCloudSupply");
					var liuSanniangRelation = reader.NextString("liuSanniangRelation");
					var yequeAuthoritySeed = reader.NextString("yequeAuthoritySeed");
					var blackSandClaimants = reader.NextInt32("blackSandClaimants");
					reader.EnsureConsumed();
					return StoryCommandBinder.FromUnitTask(CommitChapterThreeAsync(
						liuSanniangFinance,
						blackSandAccount,
						corePartnerCount,
						stopCloudStatus,
						stopCloudSupply,
						liuSanniangRelation,
						yequeAuthoritySeed,
						blackSandClaimants));
				})
			.Register(
				"zyty_commit_c04_direct",
				owner,
				nameof(CommitChapterFourDirectAsync),
				[
					StoryInvocationParameterDescriptor.Required("liuJingtaoRelation", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("liuJingtaoJoined", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("oldFleetLossPercent", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("cargoLossPercent", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("liuMainShipLost", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("southSeaSupplyReductionPercent", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("centralizedRuleBias", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("pirateHostility", StoryInvocationParameterType.String),
				],
				(name, args, _) =>
				{
					var reader = new StoryInvocationArguments(name, args);
					var liuJingtaoRelation = reader.NextString("liuJingtaoRelation");
					var liuJingtaoJoined = reader.NextBoolean("liuJingtaoJoined");
					var oldFleetLossPercent = reader.NextInt32("oldFleetLossPercent");
					var cargoLossPercent = reader.NextInt32("cargoLossPercent");
					var liuMainShipLost = reader.NextBoolean("liuMainShipLost");
					var southSeaSupplyReductionPercent = reader.NextInt32("southSeaSupplyReductionPercent");
					var centralizedRuleBias = reader.NextBoolean("centralizedRuleBias");
					var pirateHostility = reader.NextString("pirateHostility");
					reader.EnsureConsumed();
					return StoryCommandBinder.FromUnitTask(CommitChapterFourDirectAsync(
						liuJingtaoRelation,
						liuJingtaoJoined,
						oldFleetLossPercent,
						cargoLossPercent,
						liuMainShipLost,
						southSeaSupplyReductionPercent,
						centralizedRuleBias,
						pirateHostility));
				})
			.Register(
				"zyty_mark_c04_lamp_lost",
				owner,
				nameof(MarkChapterFourLampLostAsync),
				[
					StoryInvocationParameterDescriptor.Required("liuJingtaoRelation", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("liuJingtaoJoined", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("oldFleetLossPercent", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("cargoLossPercent", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("southSeaSupplyReductionPercent", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("centralizedRuleBias", StoryInvocationParameterType.Boolean),
					StoryInvocationParameterDescriptor.Required("pirateHostility", StoryInvocationParameterType.String),
				],
				(name, args, _) =>
				{
					var reader = new StoryInvocationArguments(name, args);
					var liuJingtaoRelation = reader.NextString("liuJingtaoRelation");
					var liuJingtaoJoined = reader.NextBoolean("liuJingtaoJoined");
					var oldFleetLossPercent = reader.NextInt32("oldFleetLossPercent");
					var cargoLossPercent = reader.NextInt32("cargoLossPercent");
					var southSeaSupplyReductionPercent = reader.NextInt32("southSeaSupplyReductionPercent");
					var centralizedRuleBias = reader.NextBoolean("centralizedRuleBias");
					var pirateHostility = reader.NextString("pirateHostility");
					reader.EnsureConsumed();
					return StoryCommandBinder.FromUnitTask(MarkChapterFourLampLostAsync(
						liuJingtaoRelation,
						liuJingtaoJoined,
						oldFleetLossPercent,
						cargoLossPercent,
						southSeaSupplyReductionPercent,
						centralizedRuleBias,
						pirateHostility));
				})
			.Register(
				"zyty_commit_c04_recovery",
				owner,
				nameof(CommitChapterFourRecoveryAsync),
				[
					StoryInvocationParameterDescriptor.Required("recoveryRoute", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("recoveryCostPercent", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("recoveryInjuries", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("liuJingtaoRelation", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("pirateHostility", StoryInvocationParameterType.String),
				],
				(name, args, _) =>
				{
					var reader = new StoryInvocationArguments(name, args);
					var recoveryRoute = reader.NextString("recoveryRoute");
					var recoveryCostPercent = reader.NextInt32("recoveryCostPercent");
					var recoveryInjuries = reader.NextInt32("recoveryInjuries");
					var liuJingtaoRelation = reader.NextString("liuJingtaoRelation");
					var pirateHostility = reader.NextString("pirateHostility");
					reader.EnsureConsumed();
					return StoryCommandBinder.FromUnitTask(CommitChapterFourRecoveryAsync(
						recoveryRoute,
						recoveryCostPercent,
						recoveryInjuries,
						liuJingtaoRelation,
						pirateHostility));
				})
			.Register(
				"zyty_commit_c05",
				owner,
				nameof(CommitChapterFiveAsync),
				[
					StoryInvocationParameterDescriptor.Required("ningRoute", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("thirdLampState", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("thirdLampOwner", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("taixuResolution", StoryInvocationParameterType.String),
					StoryInvocationParameterDescriptor.Required("thirdLampLossCount", StoryInvocationParameterType.Int32),
					StoryInvocationParameterDescriptor.Required("northSeaAllianceSeated", StoryInvocationParameterType.Boolean),
				],
				(name, args, _) =>
				{
					var reader = new StoryInvocationArguments(name, args);
					var ningRoute = reader.NextString("ningRoute");
					var thirdLampState = reader.NextString("thirdLampState");
					var thirdLampOwner = reader.NextString("thirdLampOwner");
					var taixuResolution = reader.NextString("taixuResolution");
					var thirdLampLossCount = reader.NextInt32("thirdLampLossCount");
					var northSeaAllianceSeated = reader.NextBoolean("northSeaAllianceSeated");
					reader.EnsureConsumed();
					return StoryCommandBinder.FromUnitTask(CommitChapterFiveAsync(
						ningRoute,
						thirdLampState,
						thirdLampOwner,
						taixuResolution,
						thirdLampLossCount,
						northSeaAllianceSeated));
				});
	}
}
