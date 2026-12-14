namespace Game.Core.Model;

public sealed class GameConfig
{
	public string WorldviewId { get; set; } = "xianwu";
	public string VisualThemeId { get; set; } = "western_divine_demon";
	public string MainMenuMusic { get; set; } = "";
	public string MainMenuBackground { get; set; } = "UI.western.main_menu_background";
	public double RoundEnemyAttackAddRatio { get; set; } = 0.1d;
	public double RoundEnemyDefenceAddRatio { get; set; } = 0.08d;
	public double RoundEnemyHpAddRatio { get; set; } = 0.15d;
	public double RoundEnemyMpAddRatio { get; set; } = 0.15d;
	public int RoundsPerMaxSkillLevelIncrease { get; set; } = 2;
	public int RoundsPerNpcSkillLevelIncrease { get; set; } = 2;
	public int DefaultMaxBattleSpTime { get; set; } = 3000;
	public bool ConsoleEnabled { get; set; } = true;
	public int ChestBaseCapacity { get; set; } = 16;
	public int ChestPerRoundCapacity { get; set; } = 6;
	public int MaxExternalSkillCount { get; set; } = 12;
	public int MaxInternalSkillCount { get; set; } = 8;
	public int MaxAttribute { get; set; } = 300;
	public int MaxExternalSkillLevel { get; set; } = 20;
	public int MaxInternalSkillLevel { get; set; } = 20;
	public int MaxHpMp { get; set; } = 10000;
	public int MaxHpMpPerRound { get; set; } = 1000;
	public int MaxLevel { get; set; } = 30;
	public int BattlePlayerTeam { get; set; } = 1;
	public double BattleGoldDropChance { get; set; } = 0.005d;
	public double OrdinaryBattleDropChance { get; set; } = 0.1d;
	public int OnlineBattleReportSubmitBatchSize { get; set; } = 8;
	public int OnlineBattleReportRetryBaseDelaySeconds { get; set; } = 60;
	public int OnlineBattleReportRetryMaxDelaySeconds { get; set; } = 3600;
  public string InitialStorySegmentId { get; set; } = "western.c01.workbench";
	public string InitialMudRoomId { get; set; } = "";
  public string PostStorySandboxMudRoomId { get; set; } = "";
  public int PostStorySandboxElapsedYears { get; set; } = 30;
	public List<string> CampaignPartyCharacterIds { get; set; } = ["主角"];

	public List<string> RandomBattleMusics { get; set; } = [];
	public List<string> EnemyRandomTalentIds { get; set; } = [
		"飘然", "斗魂", "哀歌", "奋战", "百足之虫", "真气护体", "暴躁", "金钟罩",
		"诸般封印", "刀封印", "剑封印", "奇门封印", "拳掌封印", "自我主义", "大小姐",
		"破甲", "好色", "瘸子", "白内障", "左手剑", "右臂有伤", "拳掌增益", "剑法增益",
		"刀法增益", "奇门增益", "锐眼",
	];
	public List<string> EnemyRandomTalentCrazy1Ids { get; set; } = [
		"百足之虫", "真气护体", "金钟罩", "苦命儿", "老江湖", "暴躁", "灵心慧质",
		"精打细算", "白内障", "右臂有伤", "神经病", "鲁莽",
	];
	public List<string> EnemyRandomTalentCrazy2Ids { get; set; } = [
		"斗魂", "奋战", "暴躁", "自我主义", "破甲", "铁拳无双", "素心神剑", "左右互搏",
		"博览群书", "阴谋家", "琴胆剑心", "追魂", "铁口直断", "左手剑", "拳掌增益",
		"剑法增益", "刀法增益", "奇门增益", "锐眼",
	];
	public List<string> EnemyRandomTalentCrazy3Ids { get; set; } = [
		"刀封印", "剑封印", "奇门封印", "拳掌封印", "清心", "哀歌", "幽居", "金刚",
		"嗜血狂魔", "清风", "御风", "轻功高超", "瘸子",
	];
	public List<string> LegendFemaleVoiceSfxIds { get; set; } = [
		"音效.女", "音效.女2", "音效.女3", "音效.女4",
	];
	public List<string> LegendMaleVoiceSfxIds { get; set; } = [
		"音效.男", "音效.男2", "音效.男3", "音效.男4", "音效.男5", "音效.男-哼",
	];
	public List<string> LegendEffectSfxIds { get; set; } = [
		"音效.内功攻击4", "音效.打雷", "音效.奥义1", "音效.奥义2",
		"音效.奥义3", "音效.奥义4", "音效.奥义5", "音效.奥义6",
	];
	public List<string> ZhenlongWeaponRewardIds { get; set; } = [
		"真.天龙宝剑", "玄铁剑", "冷月宝刀", "被诅咒的木刀", "真.倚天剑",
		"真.屠龙刀", "真.打狗棒", "真.灭仙爪", "打狗棒",
	];
	public List<string> ZhenlongArmorRewardIds { get; set; } = [
		"黄金重甲", "幽梦衣", "霓裳羽衣", "岳飞的重铠", "千变魔女的披风",
		"华裳", "乌蚕衣", "三清袍",
	];
	public List<string> ZhenlongAccessoryRewardIds { get; set; } = [
		"橙色灯戒", "铂金戒指", "蓝宝戒指", "水晶护符", "魔神信物", "神奇戒指",
	];
	public List<string> InitialPartyCharacterIds { get; set; } = ["主角"];
	public string RandomSoldierBasicInternalSkillId { get; set; } = "基本炼气";
	public List<string> RandomSoldierBaseTemplateIds { get; set; } = [
		"玄海散修刀客", "玄海散修符师", "合一宫戒律弟子", "合一宫归元阵师",
		"停云楼夜袭统领", "焚账使", "商仓纵火佣兵", "断药使",
		"伤兵院截门刀手", "调档针使", "灯台残印阵师", "议盟旗舰统领",
		"议盟潮阵水手", "海盗王庭回潮守卫", "旧海盟决斗手", "潮牢守卫",
	];
}
