using WindEngine.App.Services;
using MoleWorld.Windows;
using System.Diagnostics;
using MoleWorld.Simulation;
using System.Reflection;
using WindEngine;
using WindEngine.Platforms.Windows;

try
{
    if (args is ["--main-quest-continuous", var homeMap, var lastQuest])
    {
        ContinuousMainQuestTests.Run(homeMap, int.Parse(lastQuest, System.Globalization.CultureInfo.InvariantCulture));
        return 0;
    }
    if (args is ["--notification-bridge"])
    {
        ReminderRecorder.VerifySystemAdapter();
        return 0;
    }
    if (args is ["--safe-area"])
    {
        ManorSafeAreaTests.Run();
        return 0;
    }
    if (args is ["--session", "widescreen", var widescreenRoot, var widescreenImages])
        return ManorVerification.RunWidescreen(widescreenRoot, widescreenImages);
    if (args is ["--windows-profile-import", var sourceProfile, var mapFile, var screenshots])
    {
        WindowsProfileVerification.Run(sourceProfile, mapFile, screenshots);
        return 0;
    }
    if (args is ["--session", "main-quest-ranking" or "main-quest-silt" or "main-quest-silt-reload" or
        "main-quest-island" or "main-quest-island-reload" or "main-quest-chapter-reload" or
        "main-quest-375", var questRunRoot, var questRunImages])
    {
        Directory.CreateDirectory(questRunRoot);
        Directory.CreateDirectory(questRunImages);
        bool resume = args[1].EndsWith("-reload", StringComparison.Ordinal);
        using var host = CreateTestHost("摩尔庄园 · 拜访与剧情交接",
            Path.Combine(questRunRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, questRunRoot, questRunImages, resume) { VisitQuestSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "fountain-lamp-handoff" or "fountain-lamp-handoff-reload", var lightRoot, var lightImages])
    {
        Directory.CreateDirectory(lightRoot);
        Directory.CreateDirectory(lightImages);
        bool resume = args[1] == "fountain-lamp-handoff-reload";
        using var host = CreateTestHost("摩尔庄园 · 喷泉与路灯",
            Path.Combine(lightRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, lightRoot, lightImages, resume) { FountainLampSession = true });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "cleanup-dispatch" or "festival-flag-handoff" or "pepper-quest-harvest" or "yali-gift", var sessionRoot, var sessionImages])
    {
        Directory.CreateDirectory(sessionRoot);
        Directory.CreateDirectory(sessionImages);
        string caption = args[1] switch
        {
            "cleanup-dispatch" => "摩尔庄园 · 庄园大清扫",
            "pepper-quest-harvest" => "摩尔庄园 · 辣椒收获",
            "yali-gift" => "摩尔庄园 · 丫丽的食物",
            _ => "摩尔庄园 · 小旗与木椅"
        };
        using var host = CreateTestHost(caption,
            Path.Combine(sessionRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, sessionRoot, sessionImages, false)
            { FestivalFlagSession = args[1] == "festival-flag-handoff", PepperQuestHarvestSession = args[1] == "pepper-quest-harvest",
              CleanupDispatchSession = args[1] == "cleanup-dispatch", YaliGiftSession = args[1] == "yali-gift" });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "manor-camera" or "manor-focus", var cameraRoot, var cameraImages])
    {
        Directory.CreateDirectory(cameraRoot);
        Directory.CreateDirectory(cameraImages);
        using var host = CreateTestHost("摩尔庄园 · 庄园相机",
            Path.Combine(cameraRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services =>
        {
            if (args[1] == "manor-camera") return tested = new(services, cameraRoot, cameraImages, false)
                { ManorCameraSession = true, ResizeHudWindow = host.SetPreferredWindowSize };
            var pad = new ArcadeGamepadSource(services.Input);
            return tested = new(services with { Input = pad }, cameraRoot, cameraImages, false)
                { ManorCameraSession = true, ManorFocusSession = true, ArcadePad = pad };
        });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "water-source-chapter-gate", var waterSourceRoot, var waterSourceImages])
    {
        Directory.CreateDirectory(waterSourceRoot);
        Directory.CreateDirectory(waterSourceImages);
        using var host = CreateTestHost("摩尔庄园 · 水源与第十章",
            Path.Combine(waterSourceRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, waterSourceRoot, waterSourceImages, false) { WaterSourceGateSession = true });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args.Length is 4 or 5 && args[0] == "--session" &&
        (args.Length == 5 ? args[1] == "lumber-quest-handoff" : args[1] == "lumber-quest-handoff-reload"))
    {
        string lumberRoot = args[2], lumberImages = args[3];
        Directory.CreateDirectory(lumberRoot);
        Directory.CreateDirectory(lumberImages);
        bool resume = args[1] == "lumber-quest-handoff-reload";
        using var host = CreateTestHost("摩尔庄园 · 木料厂主线",
            Path.Combine(lumberRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, lumberRoot, lumberImages, resume)
            { LumberQuestHandoffSession = true, LumberQuestSourceManor = resume ? null : args[4] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "bridge-quest-handoff" or "bridge-quest-handoff-reload" or
        "gourd-quest-handoff" or "gourd-quest-handoff-reload" or
        "bakery-quest-handoff" or "bakery-quest-handoff-reload", var handoffRoot, var handoffImages])
    {
        Directory.CreateDirectory(handoffRoot);
        Directory.CreateDirectory(handoffImages);
        bool resume = args[1].EndsWith("-reload", StringComparison.Ordinal);
        bool gourd = args[1].StartsWith("gourd-", StringComparison.Ordinal);
        bool bakery = args[1].StartsWith("bakery-", StringComparison.Ordinal);
        using var host = CreateTestHost(bakery ? "摩尔庄园 · 面包房主线" : gourd ? "摩尔庄园 · 葫芦与小木头主线" : "摩尔庄园 · 小木桥主线",
            Path.Combine(handoffRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, handoffRoot, handoffImages, resume)
            { BridgeQuestHandoffSession = !gourd && !bakery, GourdQuestHandoffSession = gourd, BakeryQuestHandoffSession = bakery });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "stall-quest-handoff" or "pet-quest-handoff", var shopQuestRoot, var shopQuestImages])
    {
        Directory.CreateDirectory(shopQuestRoot);
        Directory.CreateDirectory(shopQuestImages);
        using var host = CreateTestHost("摩尔庄园 · 商店主线", Path.Combine(shopQuestRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, shopQuestRoot, shopQuestImages, false) { ShopQuestHandoffSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "quest-guide" or "lele-home-gift" or "tutorial-edit-return", var guideRoot, var guideImages])
    {
        Directory.CreateDirectory(guideRoot);
        Directory.CreateDirectory(guideImages);
        using var host = CreateTestHost("摩尔庄园 · 首任务引导",
            Path.Combine(guideRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, guideRoot, guideImages, false)
            { QuestGuideSession = args[1] == "quest-guide", LeleHomeSession = args[1] == "lele-home-gift",
              TutorialEditReturnSession = args[1] == "tutorial-edit-return" });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "crossing-workers" or "crossing-highland", var bridgeRoot, var bridgeImages])
    {
        Directory.CreateDirectory(bridgeRoot);
        Directory.CreateDirectory(bridgeImages);
        using var host = CreateTestHost("摩尔庄园 · 小木桥",
            Path.Combine(bridgeRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, bridgeRoot, bridgeImages, false)
            { CrossingWorkerSession = true, HighlandStepsSession = args[1] == "crossing-highland",
              ResizeHudWindow = host.SetPreferredWindowSize });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "moonflower", var flowerRoot, var flowerImages])
    {
        Directory.CreateDirectory(flowerRoot);
        Directory.CreateDirectory(flowerImages);
        using var host = CreateTestHost("摩尔庄园 · 月光花",
            Path.Combine(flowerRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, flowerRoot, flowerImages, false) { MoonflowerSession = true });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "residence-construction" or "residence-construction-reload", var houseRoot, var houseImages])
    {
        Directory.CreateDirectory(houseRoot);
        Directory.CreateDirectory(houseImages);
        using var host = CreateTestHost("摩尔庄园 · 建造居民房",
            Path.Combine(houseRoot, args[1]));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, houseRoot, houseImages, false) { ResidenceConstructionSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "land-tilling" or "land-tilling-reload", var tillRoot, var tillImages])
    {
        Directory.CreateDirectory(tillRoot);
        Directory.CreateDirectory(tillImages);
        using var host = CreateTestHost("摩尔庄园 · 新田开垦",
            Path.Combine(tillRoot, args[1]));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, tillRoot, tillImages, false) { TillingSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "field-workers" or "field-workers-reload", var fieldsRoot, var fieldsImages])
    {
        Directory.CreateDirectory(fieldsRoot);
        Directory.CreateDirectory(fieldsImages);
        using var host = CreateTestHost("摩尔庄园 · 居民照料农田",
            Path.Combine(fieldsRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, fieldsRoot, fieldsImages, false) { FieldWorkerSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "candy-residents" or "candy-residents-reload", var sweetRoot, var sweetImages])
    {
        Directory.CreateDirectory(sweetRoot);
        Directory.CreateDirectory(sweetImages);
        using var host = CreateTestHost("摩尔庄园 · 居民变身糖",
            Path.Combine(sweetRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, sweetRoot, sweetImages, false) { CandyResidentSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "wilt-warning" or "wilt-warning-payment" or "wilt-warning-reload" or "wilt-warning-shortage", var wiltRoot, var wiltImages])
    {
        Directory.CreateDirectory(wiltRoot);
        Directory.CreateDirectory(wiltImages);
        using var host = CreateTestHost("摩尔庄园 · 梅森救活庄稼",
            Path.Combine(wiltRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, wiltRoot, wiltImages, false) { WiltSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "friend-animal-care" or "friend-animal-care-reload" or "friend-quick-add", var animalRoot, var animalImages])
    {
        Directory.CreateDirectory(animalRoot);
        Directory.CreateDirectory(animalImages);
        using var host = CreateTestHost("摩尔庄园 · 好友动物洗护",
            Path.Combine(animalRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, animalRoot, animalImages, false) { AnimalCareSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "island-account" or "island-account-reload", var accountRoot, var accountImages])
    {
        Directory.CreateDirectory(accountRoot);
        Directory.CreateDirectory(accountImages);
        using var host = CreateTestHost("摩尔庄园 · 黄金岛账户",
            Path.Combine(accountRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, accountRoot, accountImages, false) { IslandAccountSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "construction-speedup" or "construction-speedup-reload" or "construction-art" or
        "building-workers" or "building-workers-reload", var constructionRoot, var constructionImages])
    {
        Directory.CreateDirectory(constructionRoot);
        Directory.CreateDirectory(constructionImages);
        using var host = CreateTestHost("摩尔庄园 · 建筑工程房施工",
            Path.Combine(constructionRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, constructionRoot, constructionImages, false) { ConstructionSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "guest-island" or "guest-island-reload", var guestRoot, var guestImages])
    {
        Directory.CreateDirectory(guestRoot);
        Directory.CreateDirectory(guestImages);
        using var host = CreateTestHost("摩尔庄园 · 访友黄金岛", Path.Combine(guestRoot,"userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services,guestRoot,guestImages,false) { GuestIslandSession=args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "manor-yield-card" or "manor-yield-card-reload" or "member-harvest" or "member-harvest-reload", var cardRoot, var cardImages])
    {
        Directory.CreateDirectory(cardRoot);
        Directory.CreateDirectory(cardImages);
        using var host = CreateTestHost("摩尔庄园 · 收益增值卡", cardRoot);
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, cardRoot, cardImages, false) { YieldCardSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "quest-recall" or "quest-recall-reload" or "quest-recall-dialogs", var recallRoot, var recallImages])
    {
        Directory.CreateDirectory(recallRoot);
        Directory.CreateDirectory(recallImages);
        using var host = CreateTestHost("摩尔庄园 · 保护水源", Path.Combine(recallRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, recallRoot, recallImages, false) { QuestRecallSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "friend-sweep" or "friend-sweep-reload", var sweepRoot, var sweepOutput])
    {
        Directory.CreateDirectory(sweepRoot);
        Directory.CreateDirectory(sweepOutput);
        using var host = CreateTestHost("摩尔庄园 · 好友扫房", Path.Combine(sweepRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, sweepRoot, sweepOutput, false) { SweepSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--friend-praises-model"])
    {
        FriendPraisesTests.Run();
        return 0;
    }
    if (args is ["--session", "water-tower" or "water-tower-reload" or "water-tower-placed" or
        "water-tower-cancel" or "water-tower-cancel-reload", var towerRoot, var towerImages])
    {
        Directory.CreateDirectory(towerRoot);
        Directory.CreateDirectory(towerImages);
        using var host = CreateTestHost("摩尔庄园 · 水塔", Path.Combine(towerRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, towerRoot, towerImages, false) { WaterTowerSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "manor-reminders", var reminderRoot, var reminderImages])
    {
        var recorder = new ReminderRecorder();
        ManorVerification? tested = null;
        using (var host = CreateTestHost("摩尔庄园 · 本地提醒",
            Path.Combine(reminderRoot, "userdata")))
            host.Run(services => tested = new(services, reminderRoot, reminderImages, false)
                { ReminderSink = recorder, NameWindow = host.WindowHandle });
        return tested?.Completed == true && recorder.Deliveries.Count == recorder.ExpectedAfterExit &&
            recorder.Deliveries[^1].Any(r => r.Id == "crop-mature") ? 0 : 1;
    }
    if (args is ["--session", "activity-center" or "activity-center-reload" or "daily-sign" or "caribbean-return"
        or "alice" or "alice-reload" or "alice-en" or "alice-hant" or "spring-poem" or "spring-poem-reload"
        or "spring-poem-en" or "spring-poem-en-reload" or "spring-poem-hant"
        or "green-rice" or "green-rice-reload" or "green-rice-en" or "green-rice-hant"
        or "lahm-spring" or "lahm-spring-reload" or "lahm-spring-en" or "lahm-spring-hant"
        or "kite" or "kite-reload" or "kite-en" or "kite-hant", var centerRoot, var centerImages])
    {
        Directory.CreateDirectory(centerRoot);
        Directory.CreateDirectory(centerImages);
        using var host = CreateTestHost("摩尔庄园 · 活动中心", Path.Combine(centerRoot,"userdata"));
        ManorVerification? tested = null;
        string systemLanguage = args[1] switch
        {
            "alice-en" or "spring-poem-en" or "spring-poem-en-reload" or "green-rice-en" or "lahm-spring-en" or "kite-en" => "en-US",
            "alice-hant" or "spring-poem-hant" or "green-rice-hant" or "lahm-spring-hant" or "kite-hant" => "zh-HK", _ => "zh-CN"
        };
        host.Run(services => tested = new(services,centerRoot,centerImages,false, systemLanguage: systemLanguage)
            { ActivityCenterSession = args[1], NameWindow = host.WindowHandle, ResizeHudWindow = host.SetPreferredWindowSize });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "seabed" or "seabed-reload" or "seabed-king" or "seabed-king-reload" or "seabed-king-abandon", var seabedRoot, var seabedImages])
    {
        Directory.CreateDirectory(seabedRoot); Directory.CreateDirectory(seabedImages);
        using var host = CreateTestHost("海底探宝", Path.Combine(seabedRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, seabedRoot, seabedImages, false) { SeabedSession = args[1] });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "coupons" or "coupons-reload", var couponRoot, var couponShots])
    {
        Directory.CreateDirectory(couponRoot);
        Directory.CreateDirectory(couponShots);
        using var host = CreateTestHost("晶玉兑换中心", Path.Combine(couponRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, couponRoot, couponShots, false) { CouponSession = args[1] });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--island-shop-yield", var shopYieldMap])
    {
        var map = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllBytes(shopYieldMap), MoleWorld.Client.Regions.IslandJson.Default.IslandMap)!;
        GoldenIslandShopYieldTests.Run(map);
        GoldenIslandQuestTests.Run(map);
        return 0;
    }
    if (args is ["--island-medal-model", var islandMap])
    {
        var map = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllBytes(islandMap), MoleWorld.Client.Regions.IslandJson.Default.IslandMap)!;
        GoldenIslandMedalTests.Run(map);
        return 0;
    }
    if (args is ["--island-edit-model", var editMap])
    {
        var map = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllBytes(editMap), MoleWorld.Client.Regions.IslandJson.Default.IslandMap)!;
        GoldenIslandEditTests.Run(map);
        return 0;
    }
    if (args is ["--island-interactive-shop-model", var interactiveShopMap])
    {
        var map = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllBytes(interactiveShopMap), MoleWorld.Client.Regions.IslandJson.Default.IslandMap)!;
        GoldenIslandInteractiveShopTests.Run(map);
        return 0;
    }
    if (args is ["--island-night-model", var nightIslandMap, var nightPositions])
    {
        var map = System.Text.Json.JsonSerializer.Deserialize(File.ReadAllBytes(nightIslandMap), MoleWorld.Client.Regions.IslandJson.Default.IslandMap)!;
        using var lightData = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(nightPositions));
        GoldenIslandNightTests.Run(map, lightData.RootElement);
        return 0;
    }
    if (args is ["--session", "building-upgrade" or "building-upgrade-reload", var upgradeRoot, var upgradeShots])
    {
        Directory.CreateDirectory(upgradeRoot);
        Directory.CreateDirectory(upgradeShots);
        using var host = CreateTestHost("建筑升级", Path.Combine(upgradeRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, upgradeRoot, upgradeShots, false) { UpgradeSession = args[1] });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "music-hall" or "music-hall-reload", var musicRoot, var musicShots])
    {
        Directory.CreateDirectory(musicRoot);
        Directory.CreateDirectory(musicShots);
        using var host = CreateTestHost("摩尔庄园 · 音乐厅",
            Path.Combine(musicRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, musicRoot, musicShots, false) { MusicHallSession = args[1] });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "housing-shortage", var shortageRoot, var shortageShots])
    {
        Directory.CreateDirectory(shortageRoot);
        Directory.CreateDirectory(shortageShots);
        using var host = CreateTestHost("住房货币不足", Path.Combine(shortageRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, shortageRoot, shortageShots, false) { HousingShortageSession = true });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "manor-ladybugs", var ladybugRoot, var ladybugShots])
    {
        Directory.CreateDirectory(ladybugRoot);
        Directory.CreateDirectory(ladybugShots);
        using var host = CreateTestHost("庄园瓢虫", Path.Combine(ladybugRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, ladybugRoot, ladybugShots, false) { LadybugSession = true });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "decoration-output" or "manor-prompts" or "ambient-decorations" or "reward-boxes", var decorationRoot, var decorationShots])
    {
        Directory.CreateDirectory(decorationRoot);
        Directory.CreateDirectory(decorationShots);
        using var host = CreateTestHost(args[1] == "ambient-decorations" ? "温泉与烧烤特效" : "摆件产出",
            Path.Combine(decorationRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, decorationRoot, decorationShots, false)
        {
            AmbientDecorationSession = args[1] == "ambient-decorations",
            RewardBoxSession = args[1] == "reward-boxes",
            DecorationOutputSession = args[1] == "decoration-output",
            ManorPromptsSession = args[1] == "manor-prompts",
            ResizeHudWindow = args[1] == "manor-prompts" ? host.SetPreferredWindowSize : null
        });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "house-remodel" or "house-remodel-reload", var housingRoot, var housingShots])
    {
        Directory.CreateDirectory(housingRoot);
        Directory.CreateDirectory(housingShots);
        using var host = CreateTestHost("住宅改建", Path.Combine(housingRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, housingRoot, housingShots, false) { RemodelSession = args[1] });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "arcade-room" or "arcade-room-reload", var roomRoot, var roomShots])
    {
        Directory.CreateDirectory(roomRoot);
        Directory.CreateDirectory(roomShots);
        using var host = CreateTestHost("小游戏房屋", Path.Combine(roomRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, roomRoot, roomShots, false) { ArcadeRoomSession = args[1] });
        return verification?.Completed == true ? 0 : 1;
    }
    int padGame = 0;
    if (args is ["--session", var padSession, var padRoot, var padShots] &&
        (padSession == "menu-pad" || padSession.StartsWith("arcade-pad-") &&
            int.TryParse(padSession.AsSpan(11), out padGame) && padGame is >= 1 and <= 4))
    {
        Directory.CreateDirectory(padRoot);
        Directory.CreateDirectory(padShots);
        using var host=CreateTestHost("小游戏手柄", Path.Combine(padRoot,"userdata"));
        ManorVerification? verification=null;
        host.Run(services =>
        {
            bool menu = padSession == "menu-pad";
            var pad = new ArcadeGamepadSource(services.Input) { ScriptedOnly = menu };
            return verification = new ManorVerification(services with { Input = pad }, padRoot, padShots, false)
                { MenuPadSession = menu, ArcadePadGame = padGame, ArcadePad = pad };
        });
        return verification?.Completed==true?0:1;
    }
    if (args is ["--session", var buildingMode, var buildingRoot, var buildingShots] &&
        buildingMode.StartsWith("building-info-") && int.TryParse(buildingMode.AsSpan(14), out int buildingId))
    {
        Directory.CreateDirectory(buildingRoot);
        Directory.CreateDirectory(buildingShots);
        using var host = CreateTestHost("建筑详情",Path.Combine(buildingRoot,"userdata"));
        ManorVerification? verification=null;
        host.Run(services => verification = new(services,buildingRoot,buildingShots,false) { BuildingDetailSession=buildingId });
        return verification?.Completed==true?0:1;
    }
    if (args is ["--session", var arcadeSession, var arcadeRoot, var arcadeShots] && arcadeSession.StartsWith("arcade-ui-") &&
        int.TryParse(arcadeSession.AsSpan(10), out int arcadeId) && arcadeId is >= 1 and <= 4)
    {
        Directory.CreateDirectory(arcadeRoot);
        Directory.CreateDirectory(arcadeShots);
        using var host = CreateTestHost("小游戏选关与结算",Path.Combine(arcadeRoot,"userdata"));
        ManorVerification? verification=null;
        host.Run(services => verification = new(services,arcadeRoot,arcadeShots,false) { ArcadeUiSession=arcadeId });
        return verification?.Completed==true ? 0 : 1;
    }
    if (args is ["--session", "divine-house" or "divine-preview" or "washroom" or "workshop-play" or "mining-quest" or "mining-four-handoff", var workshopRoot, var workshopShots])
    {
        Directory.CreateDirectory(workshopRoot);
        Directory.CreateDirectory(workshopShots);
        using var host = CreateTestHost(args[1] switch { "divine-house" or "divine-preview" => "占卜屋", "washroom" => "左左右右", _ => "矿洞与建筑工程房" },
            Path.Combine(workshopRoot,"userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services,workshopRoot,workshopShots,false)
        {
            WorkshopPlaySession = args[1] == "workshop-play",
            DivineSession = args[1] is "divine-house" or "divine-preview",
            DivineCaptureSession = args[1] == "divine-preview",
            WashRoomSession = args[1] == "washroom",
            ResizeHudWindow = host.SetPreferredWindowSize,
            MiningQuestSession = args[1] == "mining-quest",
            MiningFourHandoffSession = args[1] == "mining-four-handoff"
        });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "divine-songbird" or "divine-songbird-save" or "divine-songbird-reload", var birdRoot, var birdShots])
    {
        Directory.CreateDirectory(birdRoot);
        Directory.CreateDirectory(birdShots);
        using var host = CreateTestHost("占卜小菜鸟", Path.Combine(birdRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, birdRoot, birdShots, false)
            { DivineSongbirdSession = true, SaveDivineBird = args[1] == "divine-songbird-save", ResumeDivineBird = args[1] == "divine-songbird-reload" });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "fishing-trophies", var trophyRoot, var trophyShots])
    {
        Directory.CreateDirectory(trophyRoot);
        Directory.CreateDirectory(trophyShots);
        using var host = CreateTestHost("庄园钓鱼奖杯", Path.Combine(trophyRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services, trophyRoot, trophyShots, false) { FishingTrophySession = true });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "fishing-native", var fishRoot, var fishShots])
    {
        Directory.CreateDirectory(fishRoot);
        Directory.CreateDirectory(fishShots);
        using var host = CreateTestHost("摩尔庄园 · 钓鱼", Path.Combine(fishRoot, "userdata"));
        ManorVerification? verification = null;
        host.Run(services =>
        {
            var pad = new ArcadeGamepadSource(services.Input);
            return verification = new(services with { Input = pad }, fishRoot, fishShots, false)
                { FishingSession = true, ArcadePad = pad };
        });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session","fruit-play" or "arcade-quest-badges",var fruitRoot,var fruitShots])
    {
        Directory.CreateDirectory(fruitRoot); Directory.CreateDirectory(fruitShots);
        using var host = CreateTestHost("摩尔庄园 · 切水果",Path.Combine(fruitRoot,"userdata"));
        ManorVerification? verification = null;
        host.Run(services=>verification=new(services,fruitRoot,fruitShots,false)
            { FruitPlaySession=args[1]=="fruit-play", ArcadeQuestBadgesSession=args[1]=="arcade-quest-badges" });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "editing" or "editing-reload" or "editing-native-readback" or
        "house-stock" or "house-stock-reload" or "house-stock-returned" or
        "member-store-all" or "member-store-all-reload", var editRoot, var editShots])
    {
        Directory.CreateDirectory(editRoot);
        Directory.CreateDirectory(editShots);
        using var host = CreateTestHost("摩尔庄园 · 布置", Path.Combine(editRoot,"userdata"));
        ManorVerification? verification = null;
        host.Run(services => verification = new(services,editRoot,editShots,false) { EditingSession = args[1] });
        return verification?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "island-dispatch" or "island-dispatch-reload" or "island-dispatch-natural", var workRoot, var workImages])
    {
        Directory.CreateDirectory(workRoot);
        Directory.CreateDirectory(workImages);
        using var host = CreateTestHost("黄金岛派工",Path.Combine(workRoot,"userdata"));
        ManorVerification? run=null;
        host.Run(services=>run=new(services,workRoot,workImages,false){ IslandDispatchSession=args[1] });
        return run?.Completed==true ? 0 : 1;
    }
    if (args is ["--session", "island-medals" or "island-medals-reload", var islandMedalRoot, var islandMedalImages])
    {
        Directory.CreateDirectory(islandMedalRoot);
        Directory.CreateDirectory(islandMedalImages);
        using var host = CreateTestHost("黄金岛成就",Path.Combine(islandMedalRoot,"userdata"));
        ManorVerification? verified=null;
        host.Run(services=>verified=new(services,islandMedalRoot,islandMedalImages,false){ IslandMedalSession=args[1] });
        return verified?.Completed==true ? 0 : 1;
    }
    if (args is ["--session", "island-daily" or "island-daily-reload", var dailyRoot, var dailyImages])
    {
        using var host = CreateTestHost("黄金岛每日委托", Path.Combine(dailyRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, dailyRoot, dailyImages, false) { IslandDailySession = args[1] });
        if (tested?.Completed != true) throw new InvalidOperationException("Island daily verification closed early.");
        return 0;
    }
    if (args is ["--session", "achievements", var homeMedalRoot, var homeMedalImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 成就",
            Path.Combine(homeMedalRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, homeMedalRoot, homeMedalImages, false) { AchievementSession = true });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "level-up" or "level-up-reload" or "level-up-settled", var lvRoot, var lvImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 庄园升级",
            Path.Combine(lvRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, lvRoot, lvImages, false) { LevelSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "residents" or "residents-reload" or "resident-rest" or "resident-furniture" or
        "resident-balls" or "resident-summer" or "resident-blowing" or "resident-copter", var residentRoot, var residentImages])
    {
        Directory.CreateDirectory(residentImages);
        using var host = CreateTestHost("摩尔庄园 · 招募与派遣",
            Path.Combine(residentRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, residentRoot, residentImages, false)
            { ResidentSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "free-shells" or "free-shells-reload" or "free-shells-en" or "free-shells-hant", var shellsRoot, var shellsImages])
    {
        Directory.CreateDirectory(shellsRoot);
        Directory.CreateDirectory(shellsImages);
        using var host = CreateTestHost("摩尔庄园 · 免费贝壳", Path.Combine(shellsRoot, "userdata"));
        string locale = args[1] switch { "free-shells-en" => "en-US", "free-shells-hant" => "zh-HK", _ => "zh-CN" };
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, shellsRoot, shellsImages, false, systemLanguage: locale)
            { FreeShellSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "store" or "store-wide" or "store-motion" or "store-villa" or "store-lock" or "store-stock" or "store-stock-reload", var storeRoot, var storeImages])
    {
        Directory.CreateDirectory(storeRoot);
        Directory.CreateDirectory(storeImages);
        using var host = CreateTestHost("摩尔庄园 · 原版商店",
            Path.Combine(storeRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, storeRoot, storeImages, false)
            { StoreSession = true, StoreMotionSession = args[1] is "store-motion" or "store-villa",
              StoreVillaOnly = args[1] == "store-villa", StoreLockSession = args[1] == "store-lock",
              StoreStockSession = args[1] is "store-stock" or "store-stock-reload" ? args[1] : null,
              ResizeStoreWindow = args[1] == "store-wide" ? host.SetPreferredWindowSize : null });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "authored-decoration" or "authored-decoration-reload" or "authored-decoration-returned", var decorRoot, var decorImages])
    {
        Directory.CreateDirectory(decorImages);
        using var host = CreateTestHost("摩尔庄园 · 单机原创装饰",
            Path.Combine(decorRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, decorRoot, decorImages, false)
            { AuthoredDecorationSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "nickname" or "nickname-reload" or "nickname-recover", var nameRoot, var nameImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 昵称编辑",
            Path.Combine(nameRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services =>
        {
            var input = new NicknameTestInput(services.TextInput
                ?? throw new InvalidOperationException("Nickname verification requires text input."));
            return tested = new ManorVerification(services with { TextInput = input }, nameRoot, nameImages, false)
            {
                NicknameSession = args[1], NameWindow = host.WindowHandle, NameProbe = input
            };
        });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "pet-home" or "pet-home-reload", var petHomeRoot, var petHomeImages])
    {
        Directory.CreateDirectory(petHomeImages);
        using var host = CreateTestHost("摩尔庄园 · 宠物之家", Path.Combine(petHomeRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, petHomeRoot, petHomeImages, false) { PetHomeSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "cinema" or "cinema-reload", var cinemaRoot, var cinemaImages])
    {
        Directory.CreateDirectory(cinemaImages);
        using var host = CreateTestHost("摩尔庄园 · 露天幕布电影", Path.Combine(cinemaRoot,"userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services,cinemaRoot,cinemaImages,false) { CinemaSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "manor-items" or "placed-motion" or "night-scene" or "night-scene-reload", var motionRoot, var motionImages])
    {
        Directory.CreateDirectory(motionImages);
        using var host = CreateTestHost("摩尔庄园 · 摆件动画", Path.Combine(motionRoot,"userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services,motionRoot,motionImages,false)
            { ManorItemsSession = args[1]=="manor-items", PlacedMotionSession = args[1]=="placed-motion",
              NightSceneSession = args[1].StartsWith("night-scene", StringComparison.Ordinal) ? args[1] : null });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "fields" or "fields-wide" or "flowers-shortcuts" or "fruit-shortcuts", var fieldRoot, var fieldImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 田间操作", Path.Combine(fieldRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, fieldRoot, fieldImages, false)
            {
                FieldSession = true, ResizeHudWindow = args[1] == "fields-wide" ? host.SetPreferredWindowSize : null,
                ShortcutBed = args[1] switch { "flowers-shortcuts" => 2001, "fruit-shortcuts" => FarmGame.NurseryId, _ => 0 }
            });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "travel", var routeRoot, var routeImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 庄园旅行",Path.Combine(routeRoot,"userdata"));
        ManorVerification? tested = null;
        host.Run(services=>tested=new ManorVerification(services,routeRoot,routeImages,false){RouteSession=true});
        return tested?.Completed==true ? 0 : 1;
    }
    if (args is ["--session", "quest-ui" or "calendar-patch" or "daily-work", var questRoot, var questImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 任务", Path.Combine(questRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, questRoot, questImages, false)
            { QuestAppearanceSession = args[1] == "quest-ui", CalendarPatchSession = args[1] == "calendar-patch",
                DailyWorkSession = args[1] == "daily-work" });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "ranch-animals" or "ranch-duck", var petRoot, var petImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 动物", Path.Combine(petRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, petRoot, petImages, false)
            { RanchAnimalsSession = true, RanchDuckSession = args[1] == "ranch-duck" });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "stamp-exchange" or "stamp-exchange-reload", var stampRoot, var stampImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 签到兑换", Path.Combine(stampRoot,"userdata"));
        ManorVerification? tested=null;
        host.Run(services => tested=new ManorVerification(services,stampRoot,stampImages,false){StampSession=args[1]});
        return tested?.Completed==true ? 0 : 1;
    }
    if (args is ["--session", "ui-fonts", var fontRoot, var fontImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 原版字号",
            Path.Combine(fontRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, fontRoot, fontImages, false) { TypographySession = true });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "display" or "display-reload" or "display-en" or "display-hant" or "display-textures" or "language" or "language-reload" or "title" or "title-reload" or "title-legacy" or "notification-settings" or
        "notification-settings-reload" or "notification-settings-v1" or "notification-settings-legacy", var titleRoot, var titleImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 原版标题",
            Path.Combine(titleRoot,"userdata"));
        ManorVerification? tested = null;
        host.Run(services =>
        {
            var interaction = services.Interaction
                ?? throw new InvalidOperationException("Title link verification requires system interaction.");
            var testInteraction = new SystemInteraction(interaction.PickFileAsync, interaction.SaveFileAsync, url =>
            {
                tested!.OpenedTitleLinks.Add(url);
                return Task.FromResult(true);
            }, interaction.ShowExceptionAsync);
            return tested = new ManorVerification(services with { Interaction = testInteraction }, titleRoot, titleImages, false,
                systemLanguage: args[1] switch
                {
                    "language" or "language-reload" or "display-hant" => "zh-HK",
                    "display-en" => "en-US", _ => "zh-CN"
                }) { TitleSession = args[1] };
        });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session","story-native",var storyRoot,var storyImages])
    {
        using var host=CreateTestHost("摩尔庄园 · 剧情构图",Path.Combine(storyRoot,"userdata"));
        ManorVerification? tested=null;
        host.Run(services=>tested=new ManorVerification(services,storyRoot,storyImages,false)
        { NativeStorySession=true, ResizeHudWindow=host.SetPreferredWindowSize });
        return tested?.Completed==true ? 0 : 1;
    }
    if (args is ["--session", "caribbean" or "caribbean-reload" or "caribbean-en" or "caribbean-hant", var seaRoot, var seaImages])
    {
        using var host=CreateTestHost("摩尔庄园 · 加勒比寻宝",
            Path.Combine(seaRoot,"userdata"));
        ManorVerification? tested=null;
        string culture = args[1] switch { "caribbean-en" => "en-US", "caribbean-hant" => "zh-HK", _ => "zh-CN" };
        host.Run(services=>tested=new ManorVerification(services,seaRoot,seaImages,false,systemLanguage: culture){CaribbeanSession=args[1]});
        return tested?.Completed==true ? 0 : 1;
    }
    if (args is ["--session", "level-gifts" or "level-gifts-reload" or "level-gifts-839", var giftRoot, var giftImages])
    {
        Directory.CreateDirectory(giftImages);
        using var host = CreateTestHost("摩尔庄园 · 冲级大礼包",
            Path.Combine(giftRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, giftRoot, giftImages, false) { LevelGiftSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "events" or "events-reload" or "events-recall", var eventRoot, var eventImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 活动任务",
            Path.Combine(eventRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, eventRoot, eventImages, false) { EventSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "festivals", var festivalRoot, var festivalImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 节日故事",
            Path.Combine(festivalRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, festivalRoot, festivalImages, false) { FestivalSession = true });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "crop-fields" or "crop-fruit", var cropRoot, var cropImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 批量种收",
            Path.Combine(cropRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, cropRoot, cropImages, false, cropHouseSession: true)
            { CropFamily = args[1] == "crop-fields" ? FarmGame.FieldHouseId : FarmGame.FruitHouseId });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args.Length is 1 or 2 && args[0] == "--journey")
    {
        int through = args.Length == 2 ? int.Parse(args[1]) : ManorCatalog.Default.Quests.Count;
        if (through is < 1 or > 386) throw new ArgumentOutOfRangeException(nameof(through));
        DirectoryInfo? repo = new(Directory.GetCurrentDirectory());
        while (repo != null && !File.Exists(Path.Combine(repo.FullName, "assets/manor/home.json"))) repo = repo.Parent;
        if (repo == null) throw new DirectoryNotFoundException("Cannot locate the imported home estate.");
        new ManorJourney(Path.Combine(repo.FullName, "assets")).Run(through);
        return 0;
    }
    if (args is ["--session", "friends-native" or "friends-wide", var friendRoot, var friendImages])
    {
        Directory.CreateDirectory(friendRoot);
        Directory.CreateDirectory(friendImages);
        using var host = CreateTestHost("摩尔庄园 · 好友村庄", Path.Combine(friendRoot,"userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services,friendRoot,friendImages,false)
            { FriendsSession = true, FriendsWideSession = args[1] == "friends-wide", NameWindow = host.WindowHandle,
                ResizeHudWindow = host.SetPreferredWindowSize });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "home-hud" or "vip-hud", var hudRoot, var hudImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 操作栏",
            Path.Combine(hudRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, hudRoot, hudImages, false)
            { HomeHudSession = args[1] == "home-hud", VipHudSession = args[1] == "vip-hud", ResizeHudWindow = host.SetPreferredWindowSize });
        if (tested?.Completed != true) throw new InvalidOperationException("Home HUD test closed early.");
        return 0;
    }
    if (args is ["--session", "diagnostics", var diagnosticRoot, var diagnosticImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 帧诊断", Path.Combine(diagnosticRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new(services, diagnosticRoot, diagnosticImages, false) { DiagnosticSession = true });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "farm-audio" or "farm-no-audio", var soundRoot, var soundImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 种植音效",
            Path.Combine(soundRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(args[1] == "farm-no-audio" ? services with { Audio = null } : services,
            soundRoot, soundImages, false) { FarmAudioSession = true });
        if (tested?.Completed != true) throw new InvalidOperationException("Farm sound test closed early.");
        return 0;
    }
    if (args is ["--session", "painting" or "painting-reload", var paintingRoot, var paintingImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 涂鸦验证",
            Path.Combine(paintingRoot,"userdata"));
        if (args[1] == "painting-reload") host.SetPreferredWindowSize(1248,600);
        PaintingVerification? tested = null;
        host.Run(services => tested = new PaintingVerification(services,paintingImages,args[1] == "painting-reload"));
        if (tested?.Completed != true) throw new InvalidOperationException("Painting test closed early.");
        return 0;
    }
    if (args is ["--session", "princess" or "princess-reload", var princessRoot, var princessImages])
    {
        Directory.CreateDirectory(princessImages);
        using var host = CreateTestHost("摩尔庄园 · 么么公主", Path.Combine(princessRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, princessRoot, princessImages, false) { PrincessSession = args[1] });
        return tested?.Completed == true ? 0 : 1;
    }
    if (args is ["--session", "orchard", var orchardRoot, var orchardImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 果园验证",
            Path.Combine(orchardRoot, "userdata"));
        OrchardVerification? tested = null;
        host.Run(services => tested = new OrchardVerification(services, orchardImages));
        if (tested?.Completed != true) throw new InvalidOperationException("Orchard test closed early.");
        return 0;
    }
    if (args is ["--session", "snow", var snowRoot, var snowImages])
    {
        using var host = CreateTestHost("摩尔庄园 · 冬日降雪验证",
            Path.Combine(snowRoot, "userdata"));
        SnowVerification? tested = null;
        host.Run(services => tested = new SnowVerification(services, snowImages));
        if (tested?.Completed != true) throw new InvalidOperationException("Snow verification closed early.");
        return 0;
    }
    if (args is ["--session", "plant" or "reload" or "bridge" or "boards" or "bug-kitchen" or "bug-kitchen-reload" or "ranch" or "production" or "bouquets" or "bouquets-reload" or "crop-houses" or "island" or "island-reload" or "island-late" or "island-ship" or "island-ship-reload" or "island-edit" or "island-edit-reload" or "island-cafe" or "island-cafe-reload" or "island-cafe-legacy" or "island-staff-low" or "island-staff-five" or "island-story" or "island-story-reload" or "island-apartment" or "island-apartment-reload" or "island-shops" or "island-shops-reload" or "island-restaurant" or "island-restaurant-reload" or "island-restaurant-max" or "island-shell-tree" or "island-shell-tree-reload" or "island-expansion" or "island-expansion-reload" or "island-expansion-level" or "island-viewport" or "mining-pick" or "mining-pick-reload" or "whale-art"
        or "island-balloon-arch" or "island-balloon-arch-reload" or "island-balloon-arch-finished" or "island-shop-shortages"
        or "island-decor-output" or "island-decor-output-reload" or "island-decor-output-warehouse" or "island-daily-work"
        or "island-bran" or "island-bran-reload"
        or "island-online" or "island-online-reload" or "island-online-locked" or "island-online-en" or "island-online-hant"
        or "island-catalog" or "island-catalog-reload" or "island-level-up" or "island-night", var runRoot, var images])
    {
        using var host = CreateTestHost("摩尔庄园 · 窗口验证",
            Path.Combine(runRoot, "userdata"));
        ManorVerification? tested = null;
        host.Run(services => tested = new ManorVerification(services, runRoot, images, args[1] == "reload", args[1] == "bridge",
            args[1] == "boards", args[1] == "ranch", args[1].StartsWith("island",StringComparison.Ordinal) ? args[1] : null,
            bouquetSession: args[1] is "bouquets" or "bouquets-reload", productionSession: args[1] == "production",
            miningPickSession: args[1].StartsWith("mining-pick",StringComparison.Ordinal) ? args[1] : null,
            cropHouseSession: args[1] == "crop-houses", whaleArtSession: args[1] == "whale-art",
            systemLanguage: args[1] switch { "island-online-en" => "en-US", "island-online-hant" => "zh-HK", _ => "zh-CN" })
            { BouquetReload = args[1] == "bouquets-reload", ResizeHudWindow = host.SetPreferredWindowSize, KitchenSession = args[1].StartsWith("bug-kitchen",StringComparison.Ordinal) ? args[1] : null });
        if (tested?.Completed != true) throw new InvalidOperationException("The test window closed early.");
        return 0;
    }

    const string usage = "指定场景请用 --session <场景> <临时存档目录> <截图目录>。完整回归请用 --full [--screenshots <目录>]。";
    if (args is [] or ["--help"])
    {
        Console.WriteLine(usage);
        return 0;
    }
    string output = args switch
    {
        ["--full"] => Path.GetFullPath("outputs/verification"),
        ["--full", "--screenshots", var path] => Path.GetFullPath(path),
        _ => throw new ArgumentException(usage)
    };
    Directory.CreateDirectory(output);
    string scratch = Directory.CreateTempSubdirectory("MoleWorld-window-").FullName;
    try
    {
        RunSession("plant", scratch, output);
        RunSession("fields", Path.Combine(scratch, "field-profile"), output);
        RunSession("fields-wide", Path.Combine(scratch, "field-wide-profile"), output);
        RunSession("vip-hud", Path.Combine(scratch, "vip-hud-profile"), output);
        RunSession("member-harvest", Path.Combine(scratch, "member-harvest-profile"), output);
        RunSession("member-harvest-reload", Path.Combine(scratch, "member-harvest-profile"), output);
        RunSession("flowers-shortcuts", Path.Combine(scratch, "flowers-shortcuts-profile"), output);
        RunSession("fruit-shortcuts", Path.Combine(scratch, "fruit-shortcuts-profile"), output);
        RunSession("friends-native", Path.Combine(scratch, "friend-profile"), output);
        RunSession("manor-items", Path.Combine(scratch, "manor-items"), Path.Combine(output, "manor-items"));
        RunSession("placed-motion", Path.Combine(scratch, "placed-motion"), Path.Combine(output, "placed-motion"));
        RunSession("nickname", Path.Combine(scratch, "nickname-profile"), output);
        RunSession("nickname-reload", Path.Combine(scratch, "nickname-profile"), output);
        RunSession("nickname-recover", Path.Combine(scratch, "nickname-profile"), output);
        RunSession("story-native", Path.Combine(scratch, "story-profile"), output);
        RunSession("store", Path.Combine(scratch, "store-profile"), output);
        RunSession("menu-pad", Path.Combine(scratch, "menu-pad-profile"), output);
        RunSession("free-shells", Path.Combine(scratch, "free-shells-profile"), output);
        RunSession("free-shells-reload", Path.Combine(scratch, "free-shells-profile"), output);
        foreach (string mode in new[] { "store-wide", "store-lock", "manor-focus" })
            RunSession(mode, Path.Combine(scratch, mode), Path.Combine(output, mode));
        foreach (string scenario in new[] { "store-stock", "gourd-quest-handoff", "pet-home", "member-store-all" })
        {
            string profile = Path.Combine(scratch, scenario + "-profile");
            string scenarioShots = Path.Combine(output, scenario);
            RunSession(scenario, profile, scenarioShots);
            RunSession(scenario + "-reload", profile, scenarioShots);
        }
        foreach (string mode in new[] { "authored-decoration", "authored-decoration-reload", "authored-decoration-returned" })
            RunSession(mode, Path.Combine(scratch, "authored-decoration-profile"), Path.Combine(output, "authored-decorations"));
        RunSession("travel", Path.Combine(scratch,"travel-profile"), output);
        RunSession("ui-fonts", Path.Combine(scratch, "ui-fonts"), output);
        RunSession("title", Path.Combine(scratch,"title-profile"), output);
        RunSession("language", Path.Combine(scratch, "language-profile"), output);
        RunSession("language-reload", Path.Combine(scratch, "language-profile"), output);
        RunSession("title-reload", Path.Combine(scratch,"title-profile"), output);
        RunSession("title-legacy", Path.Combine(scratch,"title-legacy-profile"), output);
        RunSession("display-textures", Path.Combine(scratch, "display-textures"), output);
        RunSession("display", Path.Combine(scratch, "display"), output);
        RunSession("display-reload", Path.Combine(scratch, "display"), output);
        RunSession("diagnostics", Path.Combine(scratch, "diagnostics"), output);
        RunSession("farm-audio", Path.Combine(scratch, "farm-audio"), output);
        RunSession("farm-no-audio", Path.Combine(scratch, "farm-no-audio"), output);
        RunSession("reload", scratch, output);
        RunSession("bridge", Path.Combine(scratch, "bridge-profile"), output);
        RunSession("snow", Path.Combine(scratch, "snow-profile"), output);
        RunSession("orchard", Path.Combine(scratch, "orchard-profile"), output);
        RunSession("resident-rest", Path.Combine(scratch, "rest-profile"), output);
        RunSession("princess", Path.Combine(scratch, "princess-profile"), output);
        RunSession("princess-reload", Path.Combine(scratch, "princess-profile"), output);
        RunSession("bug-kitchen", Path.Combine(scratch, "kitchen-profile"), output);
        RunSession("bug-kitchen-reload", Path.Combine(scratch, "kitchen-profile"), output);
        RunSession("arcade-room", Path.Combine(scratch, "room-profile"), output);
        RunSession("arcade-room-reload", Path.Combine(scratch, "room-profile"), output);
        RunSession("fruit-play", Path.Combine(scratch, "fruit-profile"), output);
        RunSession("arcade-quest-badges", Path.Combine(scratch, "arcade-quest-badges-profile"), output);
        RunSession("mining-four-handoff", Path.Combine(scratch, "mining-four-handoff-profile"), output);
        RunSession("fishing-native", Path.Combine(scratch, "fishing-profile"), output);
        RunSession("fishing-trophies", Path.Combine(scratch, "fishing-trophies-profile"), output);
        foreach (int building in new[] { 5001, 6003, 6005, 6006, 6007, 6011, 14152, 16059 })
            RunSession($"building-info-{building}", Path.Combine(scratch, $"building-info-{building}"), output);
        RunSession("workshop-play", Path.Combine(scratch, "workshop-profile"), output);
        for (int game = 1; game <= 4; game++)
            RunSession($"arcade-ui-{game}", Path.Combine(scratch, $"arcade-ui-{game}"), output);
        RunSession("boards", Path.Combine(scratch, "boards-profile"), output);
        RunSession("level-up", Path.Combine(scratch, "level-profile"), output);
        RunSession("level-up-reload", Path.Combine(scratch, "level-profile"), output);
        RunSession("level-up-settled", Path.Combine(scratch, "level-profile"), output);
        RunSession("quest-ui", Path.Combine(scratch, "quest-ui"), output);
        RunSession("calendar-patch", Path.Combine(scratch, "calendar-patch"), output);
        RunSession("daily-sign", Path.Combine(scratch, "daily-sign-profile"), output);
        RunSession("daily-work", Path.Combine(scratch, "daily-work-profile"), output);
        RunSession("island-daily-work", Path.Combine(scratch, "island-daily-work-profile"), output);
        RunSession("stamp-exchange", Path.Combine(scratch, "stamp-profile"), output);
        RunSession("stamp-exchange-reload", Path.Combine(scratch, "stamp-profile"), output);
        RunSession("level-gifts", Path.Combine(scratch, "level-gift-profile"), output);
        RunSession("level-gifts-reload", Path.Combine(scratch, "level-gift-profile"), output);
        RunSession("level-gifts-839", Path.Combine(scratch, "level-gift-839"), output);
        RunSession("events", Path.Combine(scratch, "events-profile"), output);
        RunSession("events-reload", Path.Combine(scratch, "events-profile"), output);
        RunSession("caribbean", Path.Combine(scratch, "caribbean-profile"), output);
        RunSession("caribbean-reload", Path.Combine(scratch, "caribbean-profile"), output);
        RunSession("festivals", Path.Combine(scratch, "festivals-profile"), output);
        RunSession("alice", Path.Combine(scratch, "alice-profile"), output);
        RunSession("alice-reload", Path.Combine(scratch, "alice-profile"), output);
        RunSession("spring-poem", Path.Combine(scratch, "spring-profile"), output);
        RunSession("spring-poem-reload", Path.Combine(scratch, "spring-profile"), output);
        RunSession("mining-pick", Path.Combine(scratch, "mining-pick-profile"), output);
        RunSession("mining-pick-reload", Path.Combine(scratch, "mining-pick-profile"), output);
        RunSession("whale-art", Path.Combine(scratch,"whale-art-profile"),output);
        RunSession("painting", Path.Combine(scratch, "painting-profile"), output);
        RunSession("painting-reload", Path.Combine(scratch, "painting-profile"), output);
        RunSession("ranch", Path.Combine(scratch, "ranch-profile"), output);
        RunSession("production", Path.Combine(scratch, "production-profile"), output);
        RunSession("cinema", Path.Combine(scratch, "cinema-profile"), output);
        RunSession("cinema-reload", Path.Combine(scratch, "cinema-profile"), output);
        RunSession("bouquets", Path.Combine(scratch, "bouquet-profile"), output);
        RunSession("bouquets-reload", Path.Combine(scratch, "bouquet-profile"), output);
        RunSession("house-remodel", Path.Combine(scratch, "house-remodel-profile"), output);
        RunSession("house-remodel-reload", Path.Combine(scratch, "house-remodel-profile"), output);
        foreach (string mode in new[] { "building-workers", "building-workers-reload" })
            RunSession(mode, Path.Combine(scratch, "building-workers"), Path.Combine(output, "building-workers"));
        foreach (string mode in new[] { "building-upgrade", "building-upgrade-reload" })
            RunSession(mode, Path.Combine(scratch, "upgrade-profile"), output);
        foreach (string mode in new[] { "house-stock", "house-stock-reload", "house-stock-returned" })
            RunSession(mode, Path.Combine(scratch, "house-stock-profile"), output);
        foreach (string mode in new[] { "music-hall", "music-hall-reload" })
            RunSession(mode, Path.Combine(scratch, "music-profile"), Path.Combine(output, "music-hall"));
        RunSession("crop-houses", Path.Combine(scratch, "crop-house-profile"), output);
        RunSession("crop-fields", Path.Combine(scratch, "crop-fields-profile"), output);
        RunSession("crop-fruit", Path.Combine(scratch, "crop-fruit-profile"), output);
        RunSession("island", Path.Combine(scratch, "island-profile"), output);
        RunSession("island-viewport", Path.Combine(scratch, "island-viewport"), Path.Combine(output, "island-viewport"));
        RunSession("island-daily", Path.Combine(scratch, "island-daily"), output);
        RunSession("island-dispatch", Path.Combine(scratch, "island-work-speed"), output);
        RunSession("island-dispatch-reload", Path.Combine(scratch, "island-work-speed"), output);
        RunSession("island-dispatch", Path.Combine(scratch, "island-work-clock"), output);
        RunSession("island-dispatch-natural", Path.Combine(scratch, "island-work-clock"), output);
        RunSession("island-daily-reload", Path.Combine(scratch, "island-daily"), output);
        RunSession("island-reload", Path.Combine(scratch, "island-profile"), output);
        RunSession("island-story", Path.Combine(scratch, "island-story-profile"), output);
        RunSession("island-story-reload", Path.Combine(scratch, "island-story-profile"), output);
        RunSession("island-bran", Path.Combine(scratch, "island-bran-profile"), output);
        RunSession("island-bran-reload", Path.Combine(scratch, "island-bran-profile"), output);
        RunSession("island-medals", Path.Combine(scratch, "island-medals-profile"), output);
        RunSession("island-medals-reload", Path.Combine(scratch, "island-medals-profile"), output);
        RunSession("island-apartment", Path.Combine(scratch, "island-apartment-profile"), output);
        RunSession("island-apartment-reload", Path.Combine(scratch, "island-apartment-profile"), output);
        RunSession("island-expansion-level", Path.Combine(scratch, "island-expansion-low-profile"), output);
        RunSession("island-expansion", Path.Combine(scratch, "island-expansion-profile"), output);
        RunSession("island-expansion-reload", Path.Combine(scratch, "island-expansion-profile"), output);
        RunSession("island-restaurant", Path.Combine(scratch, "island-restaurant-profile"), output);
        RunSession("island-restaurant-reload", Path.Combine(scratch, "island-restaurant-profile"), output);
        RunSession("island-restaurant-max", Path.Combine(scratch, "island-restaurant-max-profile"), output);
        RunSession("island-edit", Path.Combine(scratch,"island-edit-profile"), output);
        RunSession("island-edit-reload", Path.Combine(scratch,"island-edit-profile"), output);
        RunSession("island-cafe", Path.Combine(scratch,"island-cafe-profile"), output);
        RunSession("island-cafe-reload", Path.Combine(scratch,"island-cafe-profile"), output);
        RunSession("island-cafe-legacy", Path.Combine(scratch,"island-cafe-old-profile"), output);
        RunSession("island-ship", Path.Combine(scratch,"island-ship-profile"), output);
        RunSession("island-ship-reload", Path.Combine(scratch,"island-ship-profile"), output);
        RunSession("island-shops", Path.Combine(scratch, "island-shop-profile"), output);
        RunSession("island-shops-reload", Path.Combine(scratch, "island-shop-profile"), output);
        RunSession("island-shop-shortages", Path.Combine(scratch, "island-shop-shortages-profile"), output);
        RunSession("island-catalog", Path.Combine(scratch, "island-catalog-profile"), output);
        RunSession("island-catalog-reload", Path.Combine(scratch, "island-catalog-profile"), output);
        RunSession("island-shell-tree", Path.Combine(scratch, "island-tree-profile"), output);
        RunSession("island-shell-tree-reload", Path.Combine(scratch, "island-tree-profile"), output);
        RunSession("island-balloon-arch", Path.Combine(scratch, "island-arch-profile"), output);
        RunSession("island-balloon-arch-reload", Path.Combine(scratch, "island-arch-profile"), output);
        RunSession("island-balloon-arch-finished", Path.Combine(scratch, "island-arch-profile"), output);
        RunSession("island-decor-output", Path.Combine(scratch, "island-output-profile"), output);
        RunSession("island-decor-output-reload", Path.Combine(scratch, "island-output-profile"), output);
        RunSession("island-decor-output-warehouse", Path.Combine(scratch, "island-output-profile"), output);
        RunSession("island-level-up", Path.Combine(scratch, "island-level-up-profile"), output);
        RunSession("island-night", Path.Combine(scratch, "island-night-profile"), output);
        Console.WriteLine($"D3D11: title, story, walking, planting, watering and process restart passed. Images: {output}");
    }
    finally
    {
        Directory.Delete(scratch, recursive: true);
    }
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception);
    return 1;
}

static WindowsHost CreateTestHost(string title, string storage) => new(WindowsGraphics.Configure(
    new WindowOptions(title, storage) { Width = 1024, Height = 768 },
    Environment.GetEnvironmentVariable("MOLEWORLD_TEST_GRAPHICS") ?? "d3d11"));


static void RunSession(string mode, string root, string images)
{
    Directory.CreateDirectory(images);
    string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Missing process path.");
    var start = new ProcessStartInfo(exe) { UseShellExecute = false };
    if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
    foreach (string argument in new[] { "--session", mode, root, images })
        start.ArgumentList.Add(argument);
    using var worker = Process.Start(start) ?? throw new InvalidOperationException("Could not start the test window.");
    if (!worker.WaitForExit(120_000))
    {
        worker.Kill(entireProcessTree: true);
        worker.WaitForExit();
        throw new TimeoutException($"{mode} did not finish in two minutes.");
    }
    if (worker.ExitCode != 0) throw new InvalidOperationException($"{mode} failed with exit code {worker.ExitCode}.");
    Console.WriteLine($"PASS {mode} (PID {worker.Id})");
}
