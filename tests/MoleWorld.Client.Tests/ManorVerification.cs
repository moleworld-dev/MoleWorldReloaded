using WindEngine.Input;
using WindEngine.App;
using WindEngine.App.Storage;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using Vector2 = System.Numerics.Vector2;
using System.Runtime.InteropServices;
using MoleWorld.Client;
using MoleWorld.Simulation;
using StbImageWriteSharp;
using WindEngine;

internal sealed partial class ManorVerification(AppHostServices services, string runRoot, string images, bool reload,
    bool bridgeSession = false, bool boardSession = false, bool ranchSession = false, string? islandSession = null,
    bool bouquetSession = false, bool productionSession = false, string? miningPickSession = null, bool cropHouseSession = false,
    bool whaleArtSession = false, string systemLanguage = "zh-CN")
    : ManorApp(services with { SystemLanguageProvider = () => systemLanguage })
{
    private new GameStorage Storage => base.Storage
        ?? throw new InvalidOperationException("The Windows verification host must provide game storage.");

    private IEnumerator<bool>? steps;
    private DateTimeOffset testTime = new(new DateTime(2026, 1, 1, 12, 0, reload ? 3 : 0, DateTimeKind.Local));
    private DateTimeOffset shopTestTime = new(2026,11,26,9,0,0,TimeSpan.Zero);
    protected override DateTimeOffset CurrentTime => islandSession is "island" or "island-shops" or "island-shops-reload"
        or "island-restaurant" or "island-restaurant-reload" or "island-restaurant-max" or "island-ship" or "island-ship-reload" or "island-cafe" or "island-cafe-reload" or "island-cafe-legacy" or "island-edit" or "island-edit-reload"
        or "island-shell-tree" or "island-shell-tree-reload" or "island-shop-shortages" or "island-daily-work"
        or "island-bran" or "island-bran-reload" or "island-staff-low" or "island-staff-five"
        or "island-online" or "island-online-reload" or "island-online-locked" or "island-online-en" or "island-online-hant"
        or "island-decor-output" or "island-decor-output-reload" or "island-decor-output-warehouse"
        or "island-catalog" or "island-catalog-reload" or "island-night"
        or "island-balloon-arch" or "island-balloon-arch-reload" or "island-balloon-arch-finished" ? shopTestTime :
        islandSession == null ? testTime : DateTimeOffset.UtcNow;
    internal bool Completed { get; private set; }

    protected override void OnInitialize()
    {
        // The other island sessions compare unlit source pixels and use independent fixture clocks.
        if (islandSession != null && islandSession != "island-night" && Storage.UserData.Read("manor/options.bin") == null)
            Storage.UserData.Write("manor/options.bin", [2, 0, 15]);
        if (WidescreenWindow != 0) PrepareHandoffBookmark(15);
        if (ImportedProgress.HasValue) testTime = DateTimeOffset.Now;
        if (ActivityCenterSession?.StartsWith("kite", StringComparison.Ordinal) == true)
            testTime = ActivityCenterSession == "kite-reload"
                ? new(2026, 1, 2, 0, 0, 0, TimeSpan.FromHours(8))
                : new(2026, 1, 1, 12, 0, 0, TimeSpan.FromHours(8));
        if (islandSession == "island") shopTestTime = DateTimeOffset.UtcNow.AddDays(-5).AddSeconds(-20);
        if (islandSession == "island-shops-reload") shopTestTime = shopTestTime.AddSeconds(1800 + 43200);
        if (islandSession is "island-viewport" or "island-edit" or "island-balloon-arch" or "island-decor-output" or "island-catalog")
            PrepareResidentCampaign();
        if (islandSession == "island-decor-output-reload") shopTestTime = shopTestTime.AddSeconds(IslandPetHousePeriod - 1);
        if (islandSession == "island-decor-output-warehouse") shopTestTime = shopTestTime.AddSeconds(IslandPetHousePeriod * 2);
        if (islandSession == "island-balloon-arch-reload") shopTestTime = shopTestTime.AddSeconds(BalloonArchSeconds - 1);
        if (islandSession == "island-balloon-arch-finished") shopTestTime = shopTestTime.AddSeconds(BalloonArchSeconds + 1);
        if (VisitQuestSession is "main-quest-ranking" or "main-quest-silt" or "main-quest-island")
            PrepareHandoffBookmark(VisitQuestSession switch { "main-quest-ranking" => 6, "main-quest-silt" => 131, _ => 116 });
        if (VisitQuestSession == "main-quest-375") PrepareHandoffBookmark(138);
        if (DecorationOutputSession) PrepareHandoffBookmark(33);
        if (LadybugSession || MenuPadSession) PrepareResidentCampaign();
        if (ManorPromptsSession || VipHudSession) PrepareHandoffBookmark(15);
        if (ArcadeQuestBadgesSession) PrepareHandoffBookmark(46);
        if (ShopQuestHandoffSession != null) PrepareHandoffBookmark(ShopQuestHandoffSession == "stall-quest-handoff" ? 48 : 52);
        if (StoreMotionSession || HomeHudSession || FreeShellSession != null || NightSceneSession == "night-scene") PrepareResidentCampaign();
        if (AuthoredDecorationSession == "authored-decoration") PrepareResidentCampaign();
        if (FishingTrophySession) PrepareResidentCampaign();
        if (DivineSongbirdSession) PrepareResidentCampaign();
        if (AmbientDecorationSession || RewardBoxSession)
        {
            PrepareResidentCampaign();
            frameClockPaused = true;
        }
        if (FountainLampSession && !reload)
        {
            PrepareHandoffBookmark(21);
            Storage.UserData.Write("manor/options.bin", [2, 4, 15]);
        }
        if (FestivalFlagSession || YaliGiftSession) PrepareResidentCampaign();
        // The gift cooldown crosses midnight. Compare the unlit prompt against the source atlas.
        if (YaliGiftSession) Storage.UserData.Write("manor/options.bin", [2, 0, 15]);
        if (PepperQuestHarvestSession) PrepareHandoffBookmark(16);
        if (CleanupDispatchSession) PrepareHandoffBookmark(17);
        if (RanchDuckSession) PrepareHandoffBookmark(27);
        if (ManorCameraSession) PrepareResidentCampaign();
        if (MiningQuestSession) PrepareHandoffBookmark(14);
        if (MiningFourHandoffSession) PrepareHandoffBookmark(32);
        if (WaterSourceGateSession) PrepareHandoffBookmark(10);
        if (HighlandStepsSession) PrepareHandoffBookmark(45);
        if (LumberQuestSourceManor != null) PrepareLumberQuestSource();
        if (!reload && (BridgeQuestHandoffSession || GourdQuestHandoffSession || BakeryQuestHandoffSession))
            PrepareHandoffBookmark(BakeryQuestHandoffSession ? 8 : GourdQuestHandoffSession ? 7 : 6);
        if (TutorialEditReturnSession || LeleHomeSession || ResidentSession is "residents" or "resident-rest" || ConstructionSession is "construction-speedup" or "building-workers" || ResidenceConstructionSession != null || MoonflowerSession || CrossingWorkerSession ||
            IslandAccountSession == "island-account" || AnimalCareSession == "friend-animal-care" || QuestRecallSession == "quest-recall" || productionSession ||
            UpgradeSession == "building-upgrade")
            PrepareResidentCampaign();
        if (NicknameSession == "nickname") PrepareLegacyProfile();
        if (NicknameSession == "nickname-recover") Storage!.UserData.Write(ProfilePath, "MWP2"u8);
        if (TitleSession is "title-legacy" or "notification-settings-legacy") Storage.UserData.Write("manor/music.bin", [1]);
        if (TitleSession == "notification-settings-v1") Storage.UserData.Write("manor/options.bin", [1,1]);
        if (EventSession != null)
        {
            testTime = new(2026, 11, 30, 23, 55, 0, TimeSpan.FromHours(8));
            if (EventSession == "events-reload") testTime = testTime.AddMinutes(10);
        }
        base.OnInitialize();
        EnableWideFrameCapture();
        if (islandSession == "island-viewport") SupplyWarehouseFunds();
        RunWhenInactive = true;
    }

    protected override void OnDraw(DrawingContext graphics, double interpolation)
    {
        base.OnDraw(graphics, interpolation);
        // Existing specialist sessions continue after dismissing a genuine level-up, as a player would.
        if (LevelSession == null && islandSession != "island-level-up" && DisplayedManorLevel.HasValue)
        { Tap(new(IpadUi.LevelupOkButton.X, Height - IpadUi.LevelupOkButton.Y)); return; }
        steps ??= Play().GetEnumerator();
        if (steps.MoveNext()) return;
        Completed = true;
        RequestExit();
    }

    private IEnumerable<bool> Play()
    {
        if (WidescreenWindow != 0)
        {
            foreach (bool frame in VerifyWidescreen()) yield return frame;
            yield break;
        }
        if (ImportedProgress is { } progress)
        {
            foreach (bool frame in VerifyImportedWindow(progress.Level, progress.Quest)) yield return frame;
            yield break;
        }
        if (VisitQuestSession != null)
        {
            foreach (bool frame in VerifyVisitQuests(VisitQuestSession)) yield return frame;
            yield break;
        }
        if (ShopQuestHandoffSession != null)
        {
            foreach (bool frame in VerifyShopQuestHandoff(ShopQuestHandoffSession == "stall-quest-handoff")) yield return frame;
            yield break;
        }
        if (ManorPromptsSession)
        {
            foreach (bool frame in VerifyManorPrompts()) yield return frame;
            yield break;
        }
        if (DecorationOutputSession)
        {
            foreach (bool frame in VerifyDecorationOutput()) yield return frame;
            yield break;
        }
        if (RewardBoxSession)
        {
            foreach (bool frame in VerifyRewardBoxes()) yield return frame;
            yield break;
        }
        if (AmbientDecorationSession)
        {
            foreach (bool frame in VerifyAmbientDecorations()) yield return frame;
            yield break;
        }
        if (LadybugSession)
        {
            foreach (bool frame in VerifyLadybugs()) yield return frame;
            yield break;
        }
        if (FountainLampSession)
        {
            foreach (bool frame in VerifyFountainLampHandoff(reload)) yield return frame;
            yield break;
        }
        if (YaliGiftSession)
        {
            foreach (bool frame in VerifyYaliGift()) yield return frame;
            yield break;
        }
        if (CleanupDispatchSession)
        {
            foreach (bool frame in VerifyCleanupDispatch()) yield return frame;
            yield break;
        }
        if (PepperQuestHarvestSession)
        {
            foreach (bool frame in VerifyPepperQuestHarvest()) yield return frame;
            yield break;
        }
        if (FestivalFlagSession)
        {
            foreach (bool frame in VerifyFestivalFlagHandoff()) yield return frame;
            yield break;
        }
        if (ManorCameraSession)
        {
            foreach (bool frame in ManorFocusSession ? VerifyManorFocus() : VerifyManorCamera()) yield return frame;
            yield break;
        }
        if (WaterSourceGateSession)
        {
            foreach (bool frame in VerifyWaterSourceGate()) yield return frame;
            yield break;
        }
        if (LumberQuestHandoffSession)
        {
            foreach (bool frame in VerifyLumberQuestHandoff(reload)) yield return frame;
            yield break;
        }
        if (BakeryQuestHandoffSession)
        {
            foreach (bool frame in VerifyBakeryQuestHandoff(reload)) yield return frame;
            yield break;
        }
        if (GourdQuestHandoffSession)
        {
            foreach (bool frame in VerifyGourdQuestHandoff(reload)) yield return frame;
            yield break;
        }
        if (BridgeQuestHandoffSession)
        {
            foreach (bool frame in VerifyBridgeQuestHandoff(reload)) yield return frame;
            yield break;
        }
        if (TutorialEditReturnSession)
        {
            foreach (bool frame in VerifyTutorialEditReturn()) yield return frame;
            yield break;
        }
        if (LeleHomeSession)
        {
            foreach (bool frame in VerifyHomeLeleGift()) yield return frame;
            yield break;
        }
        if (QuestGuideSession)
        {
            foreach (bool frame in VerifyQuestGuide()) yield return frame;
            yield break;
        }
        if (CrossingWorkerSession)
        {
            foreach (bool frame in HighlandStepsSession ? VerifyHighlandSteps() : VerifyCrossingWorkers()) yield return frame;
            yield break;
        }
        if (MoonflowerSession)
        {
            foreach (bool frame in VerifyMoonflower()) yield return frame;
            yield break;
        }
        if (ResidenceConstructionSession != null)
        {
            foreach (bool frame in VerifyResidenceConstruction(ResidenceConstructionSession == "residence-construction-reload")) yield return frame;
            yield break;
        }
        if (TillingSession != null)
        {
            foreach (bool frame in VerifyLandTilling(TillingSession == "land-tilling-reload")) yield return frame;
            yield break;
        }
        if (FieldWorkerSession != null)
        {
            foreach (bool frame in VerifyFieldWorkers(FieldWorkerSession == "field-workers-reload")) yield return frame;
            yield break;
        }
        if (CandyResidentSession != null)
        {
            foreach (bool frame in VerifyCandyResidents(CandyResidentSession == "candy-residents-reload")) yield return frame;
            yield break;
        }
        if (WiltSession != null)
        {
            foreach (bool frame in VerifyWiltWarning(WiltSession)) yield return frame;
            yield break;
        }
        if (AnimalCareSession != null)
        {
            foreach (bool frame in VerifyFriendAnimalCare(AnimalCareSession == "friend-animal-care-reload")) yield return frame;
            yield break;
        }
        if (IslandAccountSession != null)
        {
            foreach (bool frame in VerifyIslandAccount(IslandAccountSession == "island-account-reload")) yield return frame;
            yield break;
        }
        if (ConstructionSession != null)
        {
            if (ConstructionSession == "construction-art")
            {
                foreach (bool frame in VerifyConstructionArt()) yield return frame;
                yield break;
            }
            foreach (bool frame in VerifyConstructionSpeedup(ConstructionSession is "construction-speedup-reload" or "building-workers-reload")) yield return frame;
            yield break;
        }
        if (GuestIslandSession != null)
        {
            foreach (bool frame in VerifyGuestIsland(GuestIslandSession == "guest-island-reload")) yield return frame;
            yield break;
        }
        if (YieldCardSession != null)
        {
            if (YieldCardSession.StartsWith("member-harvest", StringComparison.Ordinal))
            {
                foreach (bool frame in VerifyMemberHarvest(YieldCardSession == "member-harvest-reload")) yield return frame;
                yield break;
            }
            foreach (bool frame in VerifyYieldCard(YieldCardSession == "manor-yield-card-reload")) yield return frame;
            yield break;
        }
        if (QuestRecallSession != null)
        {
            foreach (bool frame in VerifyQuestRecall(QuestRecallSession == "quest-recall-reload")) yield return frame;
            yield break;
        }
        if (SweepSession != null)
        {
            foreach (bool frame in VerifyFriendSweep(SweepSession == "friend-sweep-reload")) yield return frame;
            yield break;
        }
        if (WaterTowerSession != null)
        {
            foreach (bool frame in VerifyWaterTower(WaterTowerSession)) yield return frame;
            yield break;
        }
        if (ReminderSink is ReminderRecorder recorder)
        {
            foreach (bool frame in VerifyReminderLifecycle(recorder)) yield return frame;
            yield break;
        }
        if (ActivityCenterSession != null)
        {
            foreach (bool frame in VerifyActivityCenter(ActivityCenterSession == "activity-center-reload")) yield return frame;
            yield break;
        }
        if (RanchAnimalsSession)
        {
            foreach (bool frame in RanchDuckSession ? VerifyRanchDuck() : VerifyRanchAnimals()) yield return frame;
            yield break;
        }
        if (SeabedSession != null)
        {
            foreach (bool frame in VerifySeabed(SeabedSession.EndsWith("-reload", StringComparison.Ordinal) ||
                SeabedSession == "seabed-king-abandon")) yield return frame;
            yield break;
        }
        if (CouponSession != null)
        {
            foreach (bool frame in VerifyCouponExchange(CouponSession == "coupons-reload")) yield return frame;
            yield break;
        }
        if (UpgradeSession != null)
        {
            foreach (bool frame in VerifyBuildingUpgrade(UpgradeSession == "building-upgrade-reload")) yield return frame;
            yield break;
        }
        if (MusicHallSession != null)
        {
            foreach (bool frame in VerifyMusicHall(MusicHallSession == "music-hall-reload")) yield return frame;
            yield break;
        }
        if (HousingShortageSession)
        {
            foreach (bool frame in VerifyHousingShortage()) yield return frame;
            yield break;
        }
        if (RemodelSession != null)
        {
            foreach (bool frame in VerifyHouseRemodel(RemodelSession == "house-remodel-reload")) yield return frame;
            yield break;
        }
        if (ArcadeRoomSession != null)
        {
            foreach (bool frame in VerifyArcadeRoom(ArcadeRoomSession == "arcade-room-reload")) yield return frame;
            yield break;
        }
        if (KitchenSession != null)
        {
            foreach (bool frame in VerifyKitchenSession(KitchenSession == "bug-kitchen-reload")) yield return frame;
            yield break;
        }
        if (MenuPadSession)
        {
            foreach (bool frame in VerifyMenuPad()) yield return frame;
            yield break;
        }
        if (ArcadePadGame != 0)
        {
            foreach (bool frame in VerifyArcadePad()) yield return frame;
            yield break;
        }
        if (BuildingDetailSession != 0)
        {
            foreach (bool frame in VerifyBuildingDetail()) yield return frame;
            yield break;
        }
        if (ArcadeUiSession != 0)
        {
            foreach (bool frame in VerifyArcadeUi()) yield return frame;
            yield break;
        }
        if (WorkshopPlaySession)
        {
            foreach (bool frame in VerifyWorkshopPlay()) yield return frame;
            yield break;
        }
        if (DivineSession || WashRoomSession)
        {
            PrepareArcadeBoardEstate(experience: 400_000);
            Tap(new(512, 686));
            if (InCampaign) Key(KeyCode.Escape);
            foreach (bool frame in WashRoomSession ? VerifyWashRoom() : VerifyDivine()) yield return frame;
            yield break;
        }
        if (DivineSongbirdSession)
        {
            foreach (bool frame in VerifyDivineSongbird()) yield return frame;
            yield break;
        }
        if (MiningQuestSession || MiningFourHandoffSession)
        {
            foreach (bool frame in MiningFourHandoffSession ? VerifyMiningFourHandoff() : VerifyMiningQuest()) yield return frame;
            yield break;
        }
        if (FishingSession)
        {
            foreach (bool frame in VerifyFishing()) yield return frame;
            yield break;
        }
        if (FishingTrophySession)
        {
            foreach (bool frame in VerifyFishingTrophies()) yield return frame;
            yield break;
        }
        if (FruitPlaySession)
        {
            foreach (bool frame in VerifyFruitPlay()) yield return frame;
            yield break;
        }
        if (ArcadeQuestBadgesSession)
        {
            foreach (bool frame in VerifyArcadeQuestBadges()) yield return frame;
            yield break;
        }
        if (EditingSession != null)
        {
            if (EditingSession is "member-store-all" or "member-store-all-reload")
            {
                foreach (bool frame in VerifyMemberStoreAll(EditingSession == "member-store-all-reload")) yield return frame;
                yield break;
            }
            if (EditingSession.StartsWith("house-stock",StringComparison.Ordinal))
            {
                foreach (bool frame in VerifyHouseStock()) yield return frame;
                yield break;
            }
            foreach (bool frame in VerifyEditingSession(EditingSession != "editing")) yield return frame;
            yield break;
        }
        if (IslandDispatchSession != null)
        {
            foreach (bool frame in VerifyBranDispatch(IslandDispatchSession)) yield return frame;
            yield break;
        }
        if (IslandMedalSession != null)
        {
            foreach (bool frame in VerifyIslandMedals(IslandMedalSession=="island-medals-reload")) yield return frame;
            yield break;
        }
        if (IslandDailySession != null)
        {
            foreach (bool frame in VerifyIslandDaily(IslandDailySession == "island-daily-reload")) yield return frame;
            yield break;
        }
        if (PrincessSession != null)
        {
            foreach (bool frame in VerifyPrincess()) yield return frame;
            yield break;
        }
        if (LevelSession != null)
        {
            foreach (bool frame in VerifyLevelUp(LevelSession == "level-up-reload")) yield return frame;
            yield break;
        }
        if (PetHomeSession != null)
        {
            foreach (bool frame in VerifyPetHome(PetHomeSession == "pet-home-reload")) yield return frame;
            yield break;
        }
        if (NightSceneSession != null)
        {
            foreach (bool frame in VerifyNightScene()) yield return frame;
            yield break;
        }
        if (CinemaSession != null)
        {
            foreach (bool frame in VerifyCinema()) yield return frame;
            yield break;
        }
        if (ManorItemsSession)
        {
            foreach (bool frame in VerifyManorItems()) yield return frame;
            yield break;
        }
        if (PlacedMotionSession)
        {
            foreach (bool frame in VerifyPlacedMotion()) yield return frame;
            yield break;
        }
        if (FieldSession)
        {
            foreach (bool frame in ShortcutBed == 0 ? VerifyFields() : VerifyFieldShortcuts()) yield return frame;
            yield break;
        }
        if (ResidentSession != null)
        {
            var session = ResidentSession switch
            {
                "resident-rest" => VerifyResidentRest(),
                "resident-furniture" => VerifyCommunalFurniture(),
                "resident-balls" => VerifyResidentBalls(),
                "resident-summer" => VerifySummerDecorations(),
                "resident-blowing" => VerifyResidentBlowing(),
                "resident-copter" => VerifyResidentCopter(),
                _ => VerifyResidents(ResidentSession == "residents-reload")
            };
            foreach (bool frame in session) yield return frame;
            yield break;
        }
        if (NicknameSession != null)
        {
            foreach (bool frame in VerifyNickname(NicknameSession == "nickname-reload")) yield return frame;
            yield break;
        }
        if (RouteSession)
        {
            foreach (bool frame in VerifyRoute()) yield return frame;
            yield break;
        }
        if (FriendsSession)
        {
            EnterWithPrimaryTouch();
            if (InCampaign) Key(KeyCode.Escape);
            yield return true;
            foreach (bool frame in FriendsWideSession ? VerifyFriendsWide() : VerifyFriends()) yield return frame;
            yield break;
        }
        if (HomeHudSession)
        {
            Tap(new(512, 686));
            yield return true;
            foreach (bool frame in VerifyHomeHud()) yield return frame;
            yield break;
        }
        if (VipHudSession)
        {
            foreach (bool frame in VerifyVipHud()) yield return frame;
            yield break;
        }
        if (TypographySession) { VerifyTypography(); yield break; }
        if (TitleSession != null)
        {
            foreach (bool frame in VerifyTitle(TitleSession)) yield return frame;
            yield break;
        }
        if (AchievementSession)
        {
            foreach (bool frame in VerifyAchievements()) yield return frame;
            yield break;
        }
        if (AuthoredDecorationSession is {} authoredDecoration)
        {
            foreach (bool frame in VerifyAuthoredDecorations(authoredDecoration)) yield return frame;
            yield break;
        }
        if (FreeShellSession != null)
        {
            foreach (bool frame in VerifyFreeShells()) yield return frame;
            yield break;
        }
        if (StoreSession)
        {
            foreach (bool frame in StoreStockSession != null ? VerifyStoreStock(StoreStockSession == "store-stock-reload") :
                StoreLockSession ? VerifyStoreLocks() : StoreMotionSession ? VerifyStoreMotion() : VerifyNativeStore())
                yield return frame;
            yield break;
        }
        if (NativeStorySession)
        {
            foreach (bool frame in VerifyNativeStory()) yield return frame;
            yield break;
        }
        if (DiagnosticSession)
        {
            foreach (bool frame in VerifyDiagnostics()) yield return frame;
            yield break;
        }
        if (FarmAudioSession)
        {
            foreach (bool frame in VerifyFarmAudio()) yield return frame;
            yield break;
        }
        if (CaribbeanSession!=null)
        {
            foreach(bool frame in VerifyCaribbean(CaribbeanSession=="caribbean-reload")) yield return frame;
            yield break;
        }
        if (DailyWorkSession)
        {
            foreach (bool frame in VerifyDailyWork()) yield return frame;
            yield break;
        }
        if (CalendarPatchSession)
        {
            foreach (bool frame in VerifyCalendarPatch()) yield return frame;
            yield break;
        }
        if (QuestAppearanceSession)
        {
            foreach (bool frame in VerifyQuestAppearance()) yield return frame;
            yield break;
        }
        if (LevelGiftSession != null)
        {
            foreach (bool frame in VerifyLevelGifts(LevelGiftSession == "level-gifts-reload")) yield return frame;
            yield break;
        }
        if (StampSession != null)
        {
            foreach (bool frame in VerifyStampExchange()) yield return frame;
            yield break;
        }
        if (FestivalSession)
        {
            foreach (bool frame in VerifyFestivals()) yield return frame;
            yield break;
        }
        if (whaleArtSession)
        {
            foreach (bool frame in VerifyWhaleArt()) yield return frame;
            yield break;
        }
        if (cropHouseSession)
        {
            foreach (bool frame in VerifyCropHouses()) yield return frame;
            yield break;
        }
        if (miningPickSession != null)
        {
            foreach (bool frame in VerifyMiningPick(miningPickSession == "mining-pick-reload")) yield return frame;
            yield break;
        }
        if (bouquetSession)
        {
            foreach (bool frame in BouquetReload ? VerifyBouquetReload() : VerifyBouquets()) yield return frame;
            yield break;
        }
        if (boardSession) PrepareArcadeBoardEstate();
        if (ranchSession) SupplyWarehouseFunds();
        if (productionSession) PrepareProductionEstate();
        bool recordOpening = !reload && !bridgeSession && !boardSession && !ranchSession && !productionSession && islandSession == null;
        if (recordOpening)
        {
            Capture("title");
            EnterWithPrimaryTouch();
        }
        else Tap(new Vector2(512, 686));
        if (islandSession != null) base.OnUpdate(TimeSpan.Zero);
        yield return true;
        if (InCampaign)
        {
            if (recordOpening)
            {
                Tap(new(460,170));
                yield return true;
                Capture("prologue");
                for (int i = 0; i < 6; i++)
                {
                    Key(KeyCode.Right);
                    Require(InCampaign, "The seven-line opening story ended too early.");
                }
                Tap(new(128,86)); Tap(new(128,86));
                byte[]? story = Storage.UserData.Read("manor/home-story.bin");
                Require(story is { Length: 12 } && BitConverter.ToInt32(story, 4) == 2,
                    "The first chapter did not finish and save the next story ID.");
            }
            else Key(KeyCode.Escape);
            yield return true;
        }
        if (InMainQuestDialog) Key(KeyCode.Escape);
        Require(InManor, "The title button did not enter the manor.");
        if (EventSession != null)
        {
            foreach (bool frame in VerifyEvents(EventSession == "events-reload")) yield return frame;
            yield break;
        }
        if (productionSession)
        {
            foreach (bool frame in VerifyProduction()) yield return frame;
            yield break;
        }
        if (islandSession != null)
        {
            foreach (bool frame in VerifyIsland(islandSession)) yield return frame;
            yield break;
        }
        if (ranchSession)
        {
            foreach (bool frame in VerifyRanch()) yield return frame;
            yield break;
        }
        if (boardSession)
        {
            foreach (bool frame in VerifyBoards()) yield return frame;
            yield break;
        }
        if (bridgeSession)
        {
            foreach (bool frame in VerifyBridge()) yield return frame;
            yield break;
        }
        string receipt = Path.Combine(runRoot, "expected.bin");
        if (reload)
        {
            Require(AvatarId == 1, "The equipped portrait was lost after restarting the player.");
            using var input = new BinaryReader(File.OpenRead(receipt));
            var plot = new Tile(input.ReadInt32(), input.ReadInt32());
            Require(Game.Coins == input.ReadInt32(), "The coin balance was lost after restart.");
            Require(Game.GetLand(plot) == LandStage.Ready && Game.GetPlantId(plot) == FarmGame.SpinachId &&
                Game.GetPlot(plot, CurrentTime) is CropStage.Watered or CropStage.Mature, "The spinach bed was lost after restart.");
            yield break;
        }

        int[] mapFrame = Capture("manor");
        foreach (bool frame in VerifyHomeHud()) yield return frame;
        Require(Game.Map.Plots.Count == 3 && Game.OwnedCount(5001) == 1 && Game.OwnedCount(6001) == 1 &&
            Game.ResidentCount == 3 && Game.Coins == 300, "The original new player's estate did not load.");
        var startCrop = Game.Map.Plots.Single(t => Game.GetPlantId(t) == FarmGame.SpinachId);
        Require(Game.GetPlot(startCrop, CurrentTime) == CropStage.Mature &&
            Game.GetUpgradeLevel(Game.Map.Plots.Single(t => Game.GetStructureId(t) == 5001)) == 2,
            "The supplied spinach or the original level-three house was missing.");
        Tap(ToScreen(startCrop));
        Require(Game.Spinach == 1 && Game.GetPlot(startCrop, CurrentTime) == CropStage.Empty, "The original starter crop could not be harvested.");
        Key((KeyCode)'R');
        yield return true;
        Capture("residents");
        Key(KeyCode.Escape);
        Tap(new(66, 60));
        yield return true;
        Require(!InManor, "The HUD portrait did not open the personal profile.");
        Tap(new(180, 260));
        Require(AvatarId == 1, "The selected free portrait did not equip.");
        yield return true;
        var profileFrame = Capture("profile");
        MatchScreenArt(profileFrame, "IpadStoreBack", 0, 0, 8);
        MatchScreenArt(profileFrame, "IpadButtonClose", 945, 10, 8);
        MatchScreenArt(profileFrame, "ProfilePortraits", 97, 237, 2, new Rect(0, 0, 47, 47));
        MatchScreenArt(profileFrame, "ProfilePortraits", 877, 237, 2, new Rect(235, 47, 47, 47));
        MatchScreenArt(profileFrame, "ProfilePortraits", 97, 357, 2, new Rect(188, 141, 47, 47));
        MatchScreenArt(profileFrame, "ProfilePortraits", 757, 357, 2, new Rect(329, 188, 47, 47));
        Tap(new(420, 500));
        Require(AvatarId == 1, "An unavailable membership portrait was equipped.");
        yield return true;
        Capture("profile-expressions");
        Key(KeyCode.Escape);
        OpenTravelFromService();
        yield return true;
        Capture("travel");
        Tap(new(810,43));
        yield return true;
        var estateScreen=Capture("travel-local-estates");
        MatchScreenArt(estateScreen,"TravelWinter",137,483,8);
        Tap(new(508,523));
        yield return true;
        Require(Game.Map.Plots.Count == 12, "Winter estate did not load its own twelve beds.");
        Require(AvatarId == 1, "The personal portrait changed with the estate.");
        Capture("winter");
        OpenTravelFromService();
        Tap(new(810,43));
        Tap(new(508,221));
        Require(Game.Spinach == 1 && Game.GetPlot(startCrop, CurrentTime) == CropStage.Empty,
            "Revisiting the starting estate regenerated its initial spinach.");
        OpenTravelFromService();
        Tap(new(810,43));
        Tap(new(508,372));
        yield return true;
        Require(Game.Map.Plots.Count == 24, "Returning to the summer estate lost its slots.");
        Capture("summer");
        Key((KeyCode)'B');
        yield return true;
        Require(!InManor, "Shop did not open.");
        Capture("shop");
        Key(KeyCode.Escape);
        Key((KeyCode)'V');
        yield return true;
        Capture("visits");
        Tap(new(585, 512));
        Tap(new(182, 466));
        yield return true;
        Capture("visit-winter");
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Require(InManor && Game.HasVisitedNpcManor, "The local estate visit did not return or persist.");
        Key(KeyCode.Tab);
        yield return true;
        Require(!InManor, "The current quest did not open.");
        Capture("tasks");
        Key((KeyCode)'J');
        yield return true;
        Require(Game.CurrentDailyQuest != null, "The task book did not open the daily board.");
        Capture("daily-quests");
        Key((KeyCode)'C');
        yield return true;
        int footprints = Game.Footprints;
        Tap(new(271, 525));
        Tap(new(271, 525));
        yield return true;
        Require(Game.Footprints == footprints + 1 && Game.IsDateSigned(Game.DailyDate.Day),
            "The daily calendar did not keep exactly one stamp.");
        Key(KeyCode.Return);
        yield return true;
        Capture("daily-calendar");
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        Key((KeyCode)'F');
        yield return true;
        Require(!InManor, "Fishing did not open.");
        Capture("fishing");
        Key(KeyCode.Escape);
        Key(KeyCode.Escape);
        while (!InManor) yield return true;
        OpenGamesFromService();
        Tap(new(640, 460));
        yield return true;
        Require(!InManor, "The fruit game did not open.");
        Capture("cutfruit");
        Key(KeyCode.Escape);
        while (!InManor) yield return true;
        Key((KeyCode)'J');
        yield return true;
        Require(!InManor, "The story key did not open the journal.");
        int[] storyFrame = Capture("story");
        int different = 0;
        for (int i = 0; i < mapFrame.Length; i++)
            if (mapFrame[i] != storyFrame[i]) different++;
        Require(different > mapFrame.Length / 20, "Opening the story did not change the displayed page.");
        Key(KeyCode.Escape);
        yield return true;
        Require(InManor, "Escape did not return to the map.");

        Tile floor = PickFloor();
        Vector2 camera = ManorCameraReference();
        Tap(ToScreen(floor));
        yield return true;
        Require(InManor && ManorCameraReference() == camera, "A tap on empty ground leaves the camera still.");

        int coins = Game.Coins;
        BuyAtBuildingCounter(FarmGame.LandId);
        Require(EditingObject && Game.SelectedConstructionId == FarmGame.LandId, "the farm shop opens the land preview");
        Tile bed = PickVisibleTile(tile => Game.CanPreviewPlacement(null, tile, FarmGame.LandId, false, false));
        PlaceOnMap(bed);
        Require(Game.GetLand(bed) == LandStage.Building && Game.Coins == coins - 10,
            "Opening the selected plot did not start construction for 10 coins.");
        for (int i = 0; i < 120 && Game.GetLand(bed) == LandStage.Building; i++)
        {
            testTime = testTime.AddMilliseconds(200);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            yield return true;
        }
        Require(Game.GetLand(bed) == LandStage.Ready, "Construction did not produce open farmland.");
        Tap(ToScreen(bed));
        Require(ChoosingSeed, "An empty field should show the native crop selector.");
        Tap(new(802, 193));
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Planted && Game.GetPlantId(bed) == FarmGame.SpinachId &&
            Game.Coins == coins - 10, "Planting the free spinach crop failed.");
        for (int i = 0; i < 180 && Game.GetPlot(bed, CurrentTime) == CropStage.Planted; i++)
        {
            testTime = testTime.AddMilliseconds(200);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            yield return true;
        }
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Watered, "The planted crop did not receive water.");
        yield return true;
        Capture("farm");
        using var output = new BinaryWriter(File.Create(receipt));
        output.Write(bed.X);
        output.Write(bed.Y);
        output.Write(Game.Coins);
        Console.WriteLine($"Empty ground leaves the camera still. Opened land for 10 coins, planted and watered spinach on {bed}.");
    }

    private IEnumerable<bool> VerifyBridge()
    {
        // Supply progression for this dedicated shop-input scenario without modifying the user's profile.
        Require(Game.BeginFishing() && Game.CompleteFishing(1, 950) && Game.Level == 5, "level-five bridge fixture");
        var bridge = Game.Map.BridgeSites.Single(b => b.Id == FarmGame.FirstBridgeId);
        Require(bridge.Front == new Tile(110, 13) && bridge.WaterCells!.All(Game.IsWalkBlocked), "reserved river is closed before construction");
        BuyAtBuildingCounter(FarmGame.FirstBridgeId);
        yield return true;
        Require(InManor && Game.SelectedConstructionId == FarmGame.FirstBridgeId &&
            InMapView(ToScreen(bridge.Front)), "shop selected the fixed bridge site and focused the camera");
        Capture("bridge-site");
        int bridgeCoins = Game.Coins;
        PlaceOnMap(bridge.Front);
        Require(Game.GetLand(bridge.Front) == LandStage.Building &&
            Game.Coins == bridgeCoins - ManorCatalog.Default.FindItem(FarmGame.FirstBridgeId)!.CostGold &&
            bridge.WaterCells!.All(Game.IsWalkBlocked), "pointer input placed the bridge and reserved its crossing");
        testTime = testTime.AddSeconds(1799);
        yield return true;
        Require(Game.GetLand(bridge.Front) == LandStage.Building, "bridge opened before its original build time");
        testTime = testTime.AddSeconds(1);
        while (Game.GetLand(bridge.Front) != LandStage.Ready) yield return true;
        Require(bridge.Cells.All(cell => !Game.IsWalkBlocked(cell)) && Game.OwnedCount(FarmGame.FirstBridgeId) == 1,
            "completed wooden bridge opened its crossing");
        Capture("bridge-ready");
        // Isolate the midgame input and map checks from the full economy playthrough.
        Require(Game.BeginCutFruit() && Game.CompleteCutFruit(1, 4_000_000, 20_000), "midgame engineering fixture");
        foreach (int id in new[] { 15002, FarmGame.HighlandStepsId })
        {
            var suggested = Game.SuggestedCrossing(id) ?? throw new InvalidOperationException($"no original site for {id}");
            PanManorTo(suggested.Site, new(440, 350));
            BuyAtBuildingCounter(id);
            yield return true;
            Require(Game.SelectedConstructionId == id && IsMapFocusVisible(ToScreen(suggested.Site)), "the player panned to the intended crossing before choosing the item");
            if (suggested.Flipped) TapEditTool(1);
            PlaceOnMap(suggested.Site);
            Require(Game.GetLand(suggested.Site) == LandStage.Building, $"shop placement failed for {id}: {Game.Status}");
            testTime = testTime.AddSeconds(ManorCatalog.Default.FindItem(id)!.BuildSeconds);
            while (Game.GetLand(suggested.Site) != LandStage.Ready) yield return true;
            Require(Game.CrossingTiles(suggested.Site, id, suggested.Flipped).All(t => !Game.IsWalkBlocked(t)), "deck remained closed");
            Capture(id == 15002 ? "long-bridge" : "highland-steps");
        }
        var snow = new Tile(167, 11);
        Require(Game.IsWalkBlocked(snow), "uncleared snow barrier");
        int mountainCoins = Game.Coins;
        BuyAtBuildingCounter(FarmGame.ClearSnowfieldId);
        yield return true;
        Require(InManor && !EditingObject && Game.SnowfieldOpen && !Game.IsWalkBlocked(snow) &&
            Game.Coins == mountainCoins - ManorCatalog.Default.FindItem(FarmGame.ClearSnowfieldId)!.CostGold, "clear pass to snowfield from shop");
        Capture("snowfield-unlocked");
        var snowfield = new Tile(174, 11);
        Require(Game.PetRoute(new(163, 11), snowfield).LastOrDefault() == snowfield,
            "resident-style pathfinding reaches the far side of the cleared barrier");
        PanManorTo(snowfield, new(580, 430));
        yield return true;
        Capture("snowfield-arrival");
        Require(FarmGame.TryLoad(Game.Map, Game.Save(), testTime, out var restored) && restored.SnowfieldOpen &&
            !restored.IsWalkBlocked(snow) && restored.PetRoute(new(163, 11), snowfield).LastOrDefault() == snowfield, "snowfield failed to persist");
        Console.WriteLine("D3D11 shop transactions built the wooden bridge, long bridge, highland stairs and opened the snowfield.");
    }

    private void BuyAtBuildingCounter(int id)
    {
        Key((KeyCode)'B');
        SelectStoreItem(id);
        Tap(new(266, 683));
    }

    private Tile PickFloor() => PickVisibleTile(tile => !Game.IsWalkBlocked(tile) && Game.GetStructureId(tile) == 0);

    private Tile PickVisibleTile(Func<Tile, bool> matches, Vector2? target = null)
    {
        var center = target ?? new Vector2(Width / 2, Height / 2);
        return (from x in Enumerable.Range(0, Game.Map.Width)
                from y in Enumerable.Range(0, Game.Map.Height)
                let tile = new Tile(x, y)
                let screen = ToScreen(tile)
                where InMapView(screen) && matches(tile)
                orderby Vector2.DistanceSquared(screen, center)
                select tile).First();
    }

    private Vector2 ManorCameraReference() => ToScreen(Game.Map.Spawn);

    private static void SetFixtureBalance(FarmGame game, int? coins = null, int? experience = null, int? shells = null)
    {
        if (coins is int gold) typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(game, gold);
        if (experience is int xp) typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(game, xp);
        if (shells is int vip) typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(game, vip);
    }

    private static bool InMapView(Vector2 point) =>
        point.X is > 120 and < Width - 120 && point.Y is > 155 and < Height - 140;

    private void Tap(Vector2 logical)
    {
        InputPoint pixel = new(Viewport.Transform.LogicalToPixels(logical.X, logical.Y));
        Input.Dispatch(InputEvent.Mouse(new(pixel, InputButtonState.Pressed, InputButtonState.Released, 0)));
        Input.Dispatch(InputEvent.Mouse(new(pixel, InputButtonState.Released, InputButtonState.Released, 0)));
    }

    private void Key(KeyCode key)
    {
        Input.Dispatch(InputEvent.Keyboard(new InputKeyboardState([key])));
        Input.Dispatch(InputEvent.Keyboard(InputKeyboardState.Empty));
    }

    private int[] Capture(string name, int minimumColors = 512, bool presented = false)
    {
        DeviceImage frame = presented ? PresentedFrameImage : FrameImage;
        var pixels = new int[frame.Width * frame.Height];
        Render.GraphicsDriver.GetImageData(frame, pixels);
        Require(pixels.Distinct().Take(minimumColors).Count() == minimumColors, $"{name} did not render a populated scene.");
        using var file = File.Create(Path.Combine(images, name + ".png"));
        new ImageWriter().WritePng(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(),
            frame.Width, frame.Height, ColorComponents.RedGreenBlueAlpha, file);
        return pixels;
    }

    private static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
