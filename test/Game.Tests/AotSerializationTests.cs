using System.Net;
using System.Text;
using System.Text.Json;
using Game.Application;
using Game.Content.Loading;
using Game.Foundation.Abstractions;
using Game.Core.Definitions;
using Game.Core.Model;
using Game.Core.Persistence;
using Game.Core.Quest;
using Game.Core.Serialization;
using Game.Headless;
using Game.Infrastructure.Online;
using Game.Infrastructure.Persistence;

namespace Game.Tests;

public sealed class AotSerializationTests
{
    [Fact]
    public void ContentPackageReader_And_ContentJsonContext_RoundTripWithoutReflectionFallback()
    {
        var source = CreateMinimalInMemoryContentSource();
        var package = ContentPackageReader.Read(source);
        var repository = new JsonContentLoader().LoadFromPackage(package);

        Assert.Single(repository.Characters);
        Assert.Equal("Hero", repository.GetCharacter("主角").Name);
        Assert.Single(repository.Quests);
        Assert.Single(repository.StoryPrograms);
        Assert.Single(repository.WorldZones);
        Assert.Single(repository.WorldNpcs);
        Assert.Single(repository.WorldEvents);

        var packageJson = JsonSerializer.Serialize(package, GameContentJsonContext.PortableDefault.ContentPackage);
        var restoredPackage = JsonSerializer.Deserialize(packageJson, GameContentJsonContext.PortableDefault.ContentPackage);

        Assert.NotNull(restoredPackage);
        Assert.NotNull(restoredPackage!.Identity);
        Assert.Equal(package.Identity!.GameId, restoredPackage.Identity!.GameId);
        Assert.Equal(package.Identity.PackageVersion, restoredPackage.Identity.PackageVersion);
        Assert.Equal(package.Identity.ContentSchemaVersion, restoredPackage.Identity.ContentSchemaVersion);
        Assert.Equal(package.Identity.Dependencies, restoredPackage.Identity.Dependencies);
        Assert.Single(restoredPackage.Characters);
        Assert.Single(restoredPackage.StoryPrograms);
        Assert.Single(restoredPackage.WorldEvents);
    }

    [Fact]
    public void SaveGame_And_GameProfileRecord_RoundTripStrictlyViaGameCoreJsonContext()
    {
        var heroDefinition = TestContentFactory.CreateCharacterDefinition(Party.HeroCharacterId);
        var potion = new NormalItemDefinition
        {
            Id = "tea",
            Name = "青茶",
            Type = ItemType.Consumable,
            CanDrop = true,
        };
        var quest = new QuestDefinition(
            Id: "q_intro",
            Name: "初入江湖",
            Description: "拜访村长",
            Type: QuestType.Side,
            RequiredLevel: 1,
            Objectives: [new QuestObjectiveDefinition("talk", ObjectiveType.Talk, "elder", 1, "对话")],
            Reward: new QuestRewardDefinition(Experience: 0, Gold: 50));
        var repository = TestContentFactory.CreateRepository(
            characters: [heroDefinition],
            items: [potion],
            quests: [quest]);

        var state = new GameState();
        var hero = TestContentFactory.CreateCharacterInstance(Party.HeroCharacterId, heroDefinition, state.EquipmentInstanceFactory);
        state.Party.AddMember(hero);
        state.Inventory.AddItem(potion, 3);
        state.Quests.AcceptQuest(quest.Id, "elder", new DateTime(2026, 12, 8, 8, 0, 0, DateTimeKind.Utc));
        state.Extensions.SetRaw("mod.chapter", "{\"stage\":2}");

        var save = SaveGame.Create(state);
        var saveJson = JsonSerializer.Serialize(save, GameCoreJsonContext.PortableDefault.SaveGame);
        var restoredSave = JsonSerializer.Deserialize(saveJson, GameCoreJsonContext.PortableDefault.SaveGame);

        Assert.NotNull(restoredSave);
        Assert.True(SaveGameValidation.TryValidate(restoredSave!, out var errors), string.Join("; ", errors));

        var restoredState = restoredSave!.RestoreState(repository);
        Assert.True(restoredState.Quests.ActiveQuests.TryGetValue(quest.Id, out var restoredQuest));
        Assert.Equal(QuestStatus.InProgress, restoredQuest!.Status);
        Assert.Equal("elder", restoredQuest.AcceptedFromNpcId);
        Assert.Equal(new DateTime(2026, 12, 8, 8, 0, 0, DateTimeKind.Utc), restoredQuest.AcceptedTime);
        Assert.Equal("{\"stage\":2}", restoredState.Extensions.Entries["mod.chapter"]);

        var profile = new GameProfile();
        profile.UnlockAchievement("ach_1");
        profile.AddKills(4);
        var profileRecord = GameProfileRecord.Create(profile);
        var profileJson = JsonSerializer.Serialize(profileRecord, GameCoreJsonContext.PortableDefault.GameProfileRecord);
        var restoredProfileRecord = JsonSerializer.Deserialize(profileJson, GameCoreJsonContext.PortableDefault.GameProfileRecord);

        Assert.NotNull(restoredProfileRecord);
        Assert.True(restoredProfileRecord!.Restore().IsAchievementUnlocked("ach_1"));
        Assert.Equal(4, restoredProfileRecord.KillCount);
    }

    [Fact]
    public async Task HttpOnlineService_And_GmtoolTaskClient_OperateViaSourceGeneratedJson()
    {
        var handler = new StubHttpMessageHandler();
        using var onlineClient = new HttpClient(handler) { BaseAddress = new Uri("https://online.example.test/") };
        using var onlineService = new HttpOnlineService(
            onlineClient,
            new HttpOnlineServiceOptions(
                Enabled: true,
                BaseUrl: "https://online.example.test",
                TimeoutMilliseconds: 3000,
                FallbackOffline: false,
                BattleReportSigningSecret: "secret-key"),
            NullDiagnosticLogger.Instance,
            ownsClient: false,
            new FixedTestClock(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero)));

        var status = await onlineService.GetStatusAsync();
        Assert.True(status.IsOnline);
        Assert.Equal("1.2.3", status.ServerVersion);

        var capabilities = await onlineService.GetCapabilitiesAsync();
        Assert.Equal("xianwu", capabilities.WorldviewId);
        Assert.Single(capabilities.Features);
        Assert.Equal("cloud_save", capabilities.Features[0].Id);
        Assert.True(capabilities.Features[0].Enabled);

        using var gmClient = new HttpClient(handler);
        var gmtool = new GmtoolTaskClient(gmClient, new GmtoolTaskClientOptions("https://gm.example.test", "tok"));
        var tasks = await gmtool.ListTasksAsync();
        Assert.Single(tasks.Items);
        Assert.Equal("daily_login", tasks.Items[0].TaskId);

        var trigger = await gmtool.TriggerEventAsync(
            "player.login",
            new Dictionary<string, object?> { ["level"] = 5, ["vip"] = true, ["tag"] = "alpha", ["note"] = null });
        Assert.True(trigger.Success);
    }

    [Fact]
    public void HeadlessJsonContext_RoundTripsSmokeConfigAndResults()
    {
        var config = new HeadlessSmokeConfig
        {
            InitialSilver = 500,
            StoryCommandLine = "log \"ok\"",
        };
        var json = JsonSerializer.Serialize(config, GameHeadlessJsonContext.PortableDefault.HeadlessSmokeConfig);
        var restoredConfig = JsonSerializer.Deserialize(json, GameHeadlessJsonContext.PortableDefault.HeadlessSmokeConfig);
        Assert.Equal(500, restoredConfig!.InitialSilver);

        var cardResult = new CardDuelPackageSmokeResult("cardduel", "Running", 2, true, 2, true, "Completed");
        var outJson = JsonSerializer.Serialize(cardResult, GameHeadlessJsonContext.OutputIndentedCamelCase.CardDuelPackageSmokeResult);
        Assert.Contains("\"staleTokenRejected\": true", outJson, StringComparison.Ordinal);
    }

    private static IContentSource CreateMinimalInMemoryContentSource()
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["content-package.json"] = """
                { "gameId": "xianwu", "packageVersion": "1.0.0", "contentSchemaVersion": 1, "dependencies": [] }
                """,
            ["battles.json"] = "[]",
            ["characters.json"] = """
                [{ "id": "主角", "name": "Hero", "stats": { "max_hp": 100 }, "externalSkills": [], "internalSkills": [], "talentIds": [], "equipmentIds": [], "level": 1 }]
                """,
            ["external-skills.json"] = "[]",
            ["game-tips.json"] = "[]",
            ["grow-templates.json"] = "[]",
            ["internal-skills.json"] = "[]",
            ["legend-skills.json"] = "[]",
            ["maps.json"] = "[]",
            ["mud-rooms.json"] = "[]",
            ["world-npc-battles.json"] = "[]",
            ["world-npc-encounter-rules.json"] = "[]",
            ["world-triggers.json"] = "[]",
            ["world/zones.json"] = """
                [{ "id": "z1", "name": "Village", "type": "City", "tier": 1, "connects": [] }]
                """,
            ["world/npcs.json"] = """
                [{ "id": "elder", "name": "Elder", "zone": "z1", "desc": "Wise elder", "level": 5 }]
                """,
            ["world/events.json"] = """
                {
                  "format": "world_events.v1",
                  "version": 1,
                  "events": [
                    {
                      "id": "ev_welcome",
                      "name": "Welcome",
                      "description": "Arrival",
                      "trigger": "OnAction",
                      "include": { "type": "always" }
                    }
                  ]
                }
                """,
            ["resources.json"] = "[]",
            ["sects.json"] = "[]",
            ["shops.json"] = "[]",
            ["special-skills.json"] = "[]",
            ["items.json"] = """
                [{ "category": "normal", "id": "tea", "name": "青茶", "type": "consumable", "canDrop": true }]
                """,
            ["equipment-random-affixes.json"] = "[]",
            ["buffs.json"] = "[]",
            ["talents.json"] = "[]",
            ["towers.json"] = "[]",
            ["cultivation-paths.json"] = "[]",
            ["cultivation-realms.json"] = "[]",
            ["quests.json"] = """
                [{
                  "id": "q1",
                  "name": "First",
                  "description": "Go",
                  "type": "Side",
                  "requiredLevel": 1,
                  "objectives": [{ "id": "talk", "type": "Talk", "targetId": "elder", "requiredCount": 1, "description": "Talk to elder" }],
                  "reward": { "experience": 0, "gold": 50 }
                }]
                """,
            ["story/intro.story.json"] = """
                {
                  "version": 1,
                  "segments": [
                    { "name": "start", "steps": [{ "kind": "dialogue", "speaker": "N", "text": "Hi" }] }
                  ]
                }
                """,
            ["worldview.json"] = """
                {
                  "activeWorldview": "wv1",
                  "worldviews": {
                    "wv1": {
                      "id": "wv1", "name": "WV", "genre": "xianxia", "description": "desc",
                      "newbieVillage": "v", "guideNpc": "n", "guideNpcTitle": "t",
                      "powerTerm": "qi", "cultivationTerm": "xiulian"
                    }
                  }
                }
                """,
        };

        return new InMemoryContentSource(files);
    }

    private sealed class InMemoryContentSource(IReadOnlyDictionary<string, string> files) : IContentSource
    {
        public bool FileExists(string relativePath) => files.ContainsKey(Normalize(relativePath));

        public bool DirectoryExists(string relativeDirectory)
        {
            var prefix = Normalize(relativeDirectory).TrimEnd('/') + "/";
            return files.Keys.Any(key => key.StartsWith(prefix, StringComparison.Ordinal));
        }

        public IReadOnlyList<string> EnumerateFiles(string relativeDirectory, string searchPattern)
        {
            var prefix = Normalize(relativeDirectory).TrimEnd('/') + "/";
            var suffix = searchPattern.StartsWith("*.", StringComparison.Ordinal) ? searchPattern[1..] : string.Empty;
            return files.Keys
                .Where(key => key.StartsWith(prefix, StringComparison.Ordinal) &&
                              (suffix.Length == 0 || key.EndsWith(suffix, StringComparison.Ordinal)))
                .OrderBy(static key => key, StringComparer.Ordinal)
                .ToArray();
        }

        public string ReadText(string relativePath) => files[Normalize(relativePath)];

        private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');
    }

    private sealed class FixedTestClock(DateTimeOffset utcNow) : IClock
    {
        public DateTimeOffset UtcNow => utcNow;
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.AbsolutePath;
            var json = url switch
            {
                "/version" => """{"schemaVersion":1,"serverVersion":"1.2.3","contentVersion":"1.0","minClientVersion":"1.0","worldviewId":"xianwu"}""",
                "/capabilities" => """{"schemaVersion":1,"worldviewId":"xianwu","features":[{"id":"cloud_save","displayName":"Cloud Save","description":"Sync","enabled":true,"requiresOnline":true}]}""",
                "/api/v1/activities/tasks" => """{"code":0,"message":"ok","data":{"items":[{"id":1,"task_id":"daily_login","name":"Daily","description":"Desc","category":"daily","trigger_event":"player.login","trigger_conditions_json":"{}","completion_conditions_json":"{}","max_progress":1,"rewards_json":"{}","sort_order":1,"is_active":true}],"total":1,"page":1,"pageSize":50}}""",
                "/api/v1/activities/event/trigger" => """{"code":0,"message":"ok","data":{"accepted":true}}""",
                _ => """{"code":0,"message":"ok","data":null}""",
            };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            });
        }
    }
}
