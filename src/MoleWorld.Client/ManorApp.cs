using WindEngine.Input;
using WindEngine.App;
using WindEngine.App.Storage;
using WindEngine.App.Services;
using WindEngine.Audio.Playback;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Graphics.Rendering;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using WindEngine.Resources;
using WindEngine.UI.Containers;
using WindEngine.UI.Geometry;

namespace MoleWorld.Client;

public partial class ManorApp : Application
{
    public const int Width = 1024, Height = 768;
    private const UiSafeAreaEdges IgnoredSafeAreaEdges = UiSafeAreaEdges.Top | UiSafeAreaEdges.Bottom;
    private ManorViewport layout = new(DesignViewport, DesignViewport, 1, 0);

    public ManorApp(AppHostServices services) : base(services)
    {
        if (Notifications.Delivery != NotificationDelivery.Unavailable)
            ReminderSink = new ManorSystemReminders(Notifications, () => content.Text("摩尔庄园"));
    }

    private enum Estate : byte { Summer, Winter, Home }
    private Estate estate;
    private bool winter => estate == Estate.Winter;
    private string SaveKey => estate switch { Estate.Home => "manor/home.bin", Estate.Winter => "manor/winter.bin", _ => "manor/world.bin" };
    private enum Page { Title, Manor, Story, Tasks, Fishing, Shop, FreeShells, Games, CutFruit, Visits, Profile, Bugs, Mining, Travel, Residents, Island, Menu, Campaign, Plow, Divine, WashRoom, Studio, Candy, Painting, Caribbean, FieldSeeds, FieldInfo, LevelUp, Achievements, MusicHall, ArcadeRoom, HouseRemodel, BuildingInfo, Coupons, ActivityCenter, WaterTower, ConstructionInfo, WiltWarning, CandyResidentInfo, LeleGift, Camera, Vip, Oscar, PutiHelp }
    private Page page = Page.Title;
    private ManorContent content = null!;
    private ManorScene scene = null!;
    private Scenery.ManorScenery scenery = null!;
    internal virtual int? WildlifeSeed => null;
    private Scenery.WinterSnow? snow;
    internal int SnowflakeCount => page == Page.Visits ? visits.SnowflakeCount : snow?.Count ?? 0;
    private ASpriteSheet actor = null!;
    private DrawingContext designCanvas = null!;
    private DeviceImage? wideFrame;
    private DrawingContext? wideCanvas;
    private ManorHud hud = null!;
    private ManorTitle title = null!;
    private readonly Achievements.AchievementsView achievements = new();
    private int? lastWheel;
    private double titleTime;
    private ResourceLease<MusicTrack>? music;
    private Vector2 camera;
    private Tile? selected;
    private bool editing, placing;
    private string? editHint;
    private double animationTime, saveTimer;
    private (FarmGame? Farm, DateOnly Day) preparedDailyQuests;
    private long savedRevision = -1;
    private long savedCandyPositionRevision;
    private double savedPlaySeconds;
    private string? storageMessage;
    private Residents.ResidentMessageBox? manorNotice;
    private int drawCount;
    internal FarmGame Game { get; private set; } = null!;
    internal bool InManor => page == Page.Manor;
    protected DeviceImage FrameImage { get; private set; } = null!;
    protected DeviceImage PresentedFrameImage { get; private set; } = null!;
    public int FrameLimit { get; init; }
    public IManorReminderSink? ReminderSink { get; init; }
    private bool remindersScheduledOnLeave;
    protected virtual DateTimeOffset CurrentTime => DateTimeOffset.UtcNow;

    protected override void OnInitialize()
    {
        RefreshViewport();
        WindEngine.Particles.Cocos.CocosParticleModule.Register(this);
        Resources.MountAssetCatalog("mole", "mole.catalog");
        Resources.PreloadFrameBudget = TimeSpan.FromMilliseconds(2);
        language = new(Localization, Resources);
        var preference = Storage?.UserData.Read("manor/language.txt");
        languagePreference = preference == null ? "" : System.Text.Encoding.UTF8.GetString(preference);
        if (languagePreference is not ("en" or "zh-Hans" or "zh-Hant")) languagePreference = "";
        language.Select(ManorLanguage.Match(languagePreference.Length == 0 ? GetSystemLanguage() : languagePreference));
        content = new(Resources, language);
        scenery = new(content, WildlifeSeed);
        store = new(content, scenery, PlayFarmSound, () => CurrentTime);
        title = new(content);
        LoadDisplay();
        title.Viewport = ScreenViewport;
        title.SafeViewport = SafeUiViewport(title.Viewport);
        crowd.BallImpact += ShowBallImpact;
        crowd.ResidentToyConsumed += SaveProgress;
        crowd.PlayResidentDecoration = scenery.TryPlayResidentPlacedInteraction;
        crowd.PlayDecorationSound = PlayObjectTouchSound;
        crowd.CancelResidentDecoration = scenery.CancelResidentPlacedInteraction;
        LoadProfile();
        visits = new(Resources, Render, UI, Fonts, SaveProgress, friends.Praises, PraiseFriend, friends.Visitors, PlayFarmSound, OpenGuestIsland);
        LoadCampaign();
        FrameImage = Render.GraphicsDriver.CreateRenderTarget(Width, Height);
        designCanvas = Render.CreateGraphics(FrameImage);
        PresentedFrameImage = FrameImage;
        hud = new(Fonts, content);
        store.AttachControls(UI, hud, () => page == Page.Shop, () => ScreenViewport, SafeUiViewport);
        hud.AttachVillage(UI, () => VillageHudInteractive, AcceptVillagePointer, command => pendingHudCommand = command);
        hud.LayoutVillage(ScreenControlsViewport);
        AttachDialogControls();
        LoadOptions();
        estate = Storage?.UserData.Read("manor/estate.bin") switch
        {
            [0] => Estate.Summer, [1] => Estate.Winter, [2] => Estate.Home,
            _ => Estate.Home
        };
        Input.EventReceived += OnInput;
        ReminderSink?.Replace([]);
    }

    private void EnterManor()
    {
        presentedQuest = null;
        if (Game == null)
        {
            tutorialPointer = null;
            manorAnimationStart = animationTime;
            buildingAnimationStarts.Clear();
            houseSmoke?.Clear();
            snow?.Dispose();
            night?.Dispose();
            island?.Dispose();
            island = null;
            night = null;
            snow = winter ? new(Resources, Render, Width, Height) : null;
            scene = ManorScene.Load(content.Data(estate switch { Estate.Home => "Manor_home", Estate.Winter => "Manor_winter_scene", _ => "Manor_scene" }));
            actor = content.Actor("mole");
            var now = CurrentTime;
            var source = SaveSource.Missing;
            Game = OpenEstate(now)?.Read(out source) ??
                FarmGame.CreateEstate(scene.Map, now, scene.InitialObjects, startTutorial: estate == Estate.Home);
            if (source == SaveSource.Backup) storageMessage = "已从备份恢复庄园";
            if (source == SaveSource.Corrupt) storageMessage = "存档无法读取，已保留原档并新建庄园";
            Game.FormatMessage = content.Format;
            Game.NightEffectsEnabled = NightEffectsEnabled;
            Game.SceneAssignsPlowWorkers = true;
            Game.SceneAssignsResidenceWorkers = true;
            if (farmAudioSuspended)
            {
                Game.PausePlows(now);
                Game.SuspendResidenceWorkers(now);
            }
            // VillageLayer.resetPosAndZoom uses the iPad map origin for both new and restored estates.
            ManorZoom = 1;
            ResetManorCamera();
            savedRevision = source != SaveSource.Primary || Game.NeedsSaveAfterLoad ? -1 : Game.Revision;
            savedCandyPositionRevision = Game.CandyPositionRevision;
            savedPlaySeconds = Game.AchievementPlaySeconds;
            Game.ActionCompleted += OnFarmAction;
            Game.QuestWorkersChanged += OnQuestWorkforceChanged;
            Game.CandyEaten += OnCandyEaten;
            Game.SeedBedPurchased += OnPropertyPurchased;
            Game.SeedBedCompleted += OnSeedBedCompleted;
            Game.FlowerHarvested += OnFlowerHarvested;
            Game.CropHarvested += OnCropHarvested;
            Game.BuildingPurchased += OnPropertyPurchased;
            Game.BuildingCompleted += OnBuildingCompleted;
            Game.HouseRemodeled += OnHouseRemodeled;
            Game.ProductionCollected += OnProductionCollected;
            candyExperience.Clear();
            farmAmounts.Clear();
            ResetLumberMillPresentation();
            mineFlagOrder = null;
            cropFlags.Clear();
            lastCandyObservation = now.ToUnixTimeMilliseconds();
            Game.CouponHarvested += OnCouponHarvested;
            couponDrops.Clear();
            achievements.ClearNotices();
            foreach (var medal in ManorAchievements.All.Where(a => Game.AchievementIsNew(a.Id))
                         .OrderBy(a => Game.AchievementUnlockedAt(a.Id)))
                achievements.EnqueueNotice(medal.Id);
            Game.MedalAwarded += achievements.EnqueueNotice;
            ReadLevelBookmark();
        }
        ReturnToManorMap();
        if (Game.PendingDivineItem != 0 && !editing) AdvanceDivinePayout();
        PlayVillageMusic();
        SaveProgress();
        ActivateStory();
        UpdateMapResidents(CurrentTime);
    }

    private void SwitchEstate(Estate destination)
    {
        if (estate == destination) { page = Page.Manor; return; }
        // A waiting building serializes its start time from the moment this map is left.
        Game.Update(0, CurrentTime);
        if (!SaveProgress(force: true)) return;
        estate = destination;
        Storage?.UserData.Write("manor/estate.bin", [(byte)estate]);
        Game.ActionCompleted -= OnFarmAction;
        Game.QuestWorkersChanged -= OnQuestWorkforceChanged;
        Game.CandyEaten -= OnCandyEaten;
        Game.SeedBedPurchased -= OnPropertyPurchased;
        Game.SeedBedCompleted -= OnSeedBedCompleted;
        Game.FlowerHarvested -= OnFlowerHarvested;
        Game.CropHarvested -= OnCropHarvested;
        Game.BuildingPurchased -= OnPropertyPurchased;
        Game.BuildingCompleted -= OnBuildingCompleted;
        Game.HouseRemodeled -= OnHouseRemodeled;
        Game.ProductionCollected -= OnProductionCollected;
        Game.CouponHarvested -= OnCouponHarvested;
        Game.MedalAwarded -= achievements.EnqueueNotice;
        fireworks.Clear();
        Game = null!;
        mineFlagOrder = null;
        candyToDrop = 0;
        checkedStoryRevision = -1;
        selected = null;
        editing = placing = false;
        editHint = null;
        storageMessage = null;
        EnterManor();
    }

    private void SaveProgress() => SaveProgress(force: false);

    private GameSave<FarmGame>? OpenEstate(DateTimeOffset now) =>
        Storage?.UserData.OpenSave<FarmGame>(SaveKey, bytes =>
        {
            try { return FarmGame.TryLoad(scene.Map, bytes.Span, now, out var game) ? game : null; }
            catch (Exception error) when (error is EndOfStreamException or InvalidDataException or FormatException) { return null; }
        });

    private bool SaveProgress(bool force)
    {
        SavePainting();
        if (island != null) Game.SetGoldenIslandSave(island.ExportSave());
        SaveCampaign();
        if (Game == null || Storage == null) return true;
        if (page != Page.Title && !farmAudioSuspended) Game.UpdateAchievements(0);
        if (savedRevision != Game.Revision) portraitDirty |= portraits.Unlock(Game);
        SaveProfile();
        if (!force && savedRevision == Game.Revision && savedCandyPositionRevision == Game.CandyPositionRevision &&
            savedPlaySeconds == Game.AchievementPlaySeconds) return true;
        try
        {
            OpenEstate(CurrentTime)!.Write(Game.Save());
            savedRevision = Game.Revision;
            savedCandyPositionRevision = Game.CandyPositionRevision;
            savedPlaySeconds = Game.AchievementPlaySeconds;
            saveTimer = 0;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            storageMessage = "存档写入失败，稍后重试";
            saveTimer = 0;
            return false;
        }
    }

    internal Vector2 ToScreen(Tile t) => scene.Center(t) - camera;
    private static readonly Rect DesignViewport = new(0, 0, Width, Height);
    private Rect WindowViewport
    {
        get
        {
            Rect window = Viewport.EnclosingLogicalBounds;
            return new(window.X, window.Y, Math.Max(Width, window.Width), Math.Max(Height, window.Height));
        }
    }

    private Rect ScreenViewport => layout.View;
    private Rect ScreenControlsViewport => layout.SafeArea;

    private Rect SafeUiViewport(Rect view) => view.Intersection(ScreenControlsViewport);

    private void RefreshViewport()
    {
        Rect window = WindowViewport;
        UiRect safe = UI.Services.ConstrainToSafeArea(new UiRect(window.X, window.Y, window.Width, window.Height), IgnoredSafeAreaEdges);
        int left = (int)MathF.Ceiling(safe.Left), top = (int)MathF.Ceiling(safe.Top);
        var safeBounds = new Rect(left, top, Math.Max(0, (int)MathF.Floor(safe.Right) - left),
            Math.Max(0, (int)MathF.Floor(safe.Bottom) - top));
        ManorViewport next = ManorViewport.Fit(window, safeBounds);
        bool moved = layout.ScaleX != next.ScaleX || layout.OffsetX != next.OffsetX;
        layout = next;
        Input.PointerTransform = layout.PointerTransform;
        if (moved && hud != null)
        {
            // End active drags, keeping queued edges and their capture-time projection.
            Input.Dispatch(new InputEvent { Kind = InputEventKind.CancelMouse });
            Input.Dispatch(InputEvent.Touch(new(0, default, default, false, InputTouchState.CanceledAll)));
        }
    }

    private Rect MapViewport => UsesManorMapBackdrop ? ScreenViewport : DesignViewport;

    private Rect ManorWorldBounds()
    {
        int left = 0, right = scene.PixelWidth;
        if (scene.Map.SouthExpansion != null)
        {
            // VillageLayer.curVisibleArea uses completed-crossing history, separately from resident routes.
            int region = Game.ResidentBornAreaKey;
            left = (region & 2) != 0 ? 0 : 1620;
            // The east bank, highland, and snowfield open in geographic order.
            right = (region & 4) == 0 ? 3480 : (region & 8) == 0 ? 4260 : (region & 16) == 0 ? 5160 : 5580;
        }
        return new(left, 0, right - left, Game.VisibleHeightLimit ?? scene.PixelHeight);
    }

    private Vector2 ClampCamera(Vector2 p)
        => ClampToMapViewport(p, WorldViewport, ManorWorldBounds());

    internal static Vector2 ClampToMapViewport(Vector2 position, Rect view, Rect world)
    {
        return new(ClampAxis(position.X, world.X, world.Width, view.X, view.Width),
            ClampAxis(position.Y, world.Y, world.Height, view.Y, view.Height));

        static float ClampAxis(float value, int worldStart, int worldSize, int viewStart, int viewSize)
        {
            int start = worldStart - viewStart;
            int remaining = worldSize - viewSize;
            return remaining < 0 ? start + remaining * .5f : Math.Clamp(value, start, start + remaining);
        }
    }

    private Rect VisibleMapBounds()
    {
        Rect view = WorldViewport;
        if (!UsesManorMapBackdrop) return view;
        Rect world = ManorWorldBounds();
        world.X -= (int)MathF.Round(camera.X);
        world.Y -= (int)MathF.Round(camera.Y);
        return view.Intersection(world);
    }

    // Retail reset precedes its first pan at 4:3. An expanded view must fit the unlocked region immediately.
    private void ResetManorCamera() => camera = scene.Map.SouthExpansion != null && ScreenViewport == DesignViewport
        ? new(2518, 0) : ClampCamera(new(2518, 0));
    private Tile ViewCenterTile() => scene.Pick(camera + new Vector2(Width * .5f, Height * .5f));
    private void CenterManorOn(Tile tile) => camera = ClampCamera(scene.Center(tile) - new Vector2(Width * .5f, Height * .5f));

    // A presentation tick can contain zero or several fixed updates. Simulation work,
    // including retrying queued residents and eating food, must not depend on draw count.
    private void UpdateMapResidents(DateTimeOffset now)
    {
        if (!UsesManorMapBackdrop || page == Page.Vip && vipDetails || farmAudioSuspended) return;
        scenery.UpdatePlacedInteractions(Game);
        crowd.UpdateVisible(scene, Game, animationTime, now, content, VisibleSites(), actor, editing && placing ? movingStructure : null,
            showMasonPrompt: Game.WitheredCropCount(now) > 0 || estate == Estate.Home && Game.CurrentDailyQuest != null,
            showHomeNpcs: estate == Estate.Home, dispatchFood: page == Page.Manor && !editing && !farmAudioSuspended,
            foodSound: PlayFarmSound, foodReward: OnYaliFoodEaten, showOscarPrompt: estate == Estate.Home && OscarHasGoods());
    }

    protected override void OnUpdate(TimeSpan elapsed)
    {
        // A background draw cap is a presentation policy, not permission to advance a game or a work shift.
        if (!IsActive && title.Display.Background) return;
        while (Notifications.TryTakeActivation(out var payload))
            if (ManorSystemReminders.TryRead(payload, out var tile)) OpenManorReminder(tile);
        // Reclaim only after the previous draw has finished and all consumers have left the page.
        if (page is not (Page.Shop or Page.FreeShells or Page.Camera or Page.Vip) && island?.InIslandStore != true)
            content.ReleaseStore();
        if (board == null && fishing == null && cutFruit == null && washRoom == null)
            content.Arcade.Clear();
        if (page is not (Page.ActivityCenter or Page.Tasks)) content.Activities.Clear();
        if (page != Page.Visits) content.Contacts.Clear();
        if (island == null) content.IslandTerrain.Clear();
        if (page is not (Page.Campaign or Page.Story or Page.ActivityCenter or Page.Tasks) && !InIslandStory)
            content.Story.Clear();
        DispatchHudCommand();
        if (page == Page.Shop && store.HasActivation)
        {
            ApplyStoreActivation();
            lastPad = Input.Controller.ActiveGamepad.Buttons;
        }
        else if (ballWipe != null || RunDialogAction()) lastPad = Input.Controller.ActiveGamepad.Buttons;
        else PadButtons();
        if (playingScore != null && (playingScore != ActiveSpring || !playingScore.Playing ||
            storyMusic?.Value is not { IsPlaying: true } and not { IsPaused: true })) EndStoryMusic();
        SynchronizeDialogControls();
        if (nicknameEditor?.Submitted == true) FinishNicknameEdit(true);
        if (page == Page.Shop) store.AdvanceShelf();
        if (island?.InIslandStore == true) island.UpdateOfferShelf(page == Page.Island);
        if (page == Page.Title)
        {
            titleTime += elapsed.TotalSeconds;
            title.RateState = Presentation.Status.State;
        }
        if (title.Display.Quality == BackgroundQuality.Auto && !title.ReducedUnderPressure &&
            Resources.MemoryPressure != GraphicsMemoryPressure.Normal)
            ApplyBackgroundQuality();
        PreparePageImages();
        if (Game == null) return;
        if (InManor && !editing && Game.PendingDivineItem != 0) AdvanceDivinePayout();
        double dt = elapsed.TotalSeconds;
        if (InActivityCenter)
        {
            long before = Game.Revision;
            activityCenter!.Update(Game,dt);
            if (Game.Revision != before) SaveProgress();
        }
        hud.UpdateVillage(dt, page == Page.Manor && !editing && !mouseDown && finger == null &&
            keys.PressedKeys.Count == 0 && tutorialPointer?.VillageCommand == null);
        hud.LayoutVillage(ScreenControlsViewport);
        snow?.Update((float)dt);
        if (page == Page.Visits) visits.Update((float)dt, Game, CurrentTime);
        animationTime += dt;
        if (ballWipe != null && (!InManor || ballWipeGame != Game || animationTime - ballWipeStarted >= 8.5))
            CloseBallWipe();
        if (farmAmounts.Count != 0) farmAmounts.RemoveAll(p => animationTime - p.Start >= 3);
        couponDrops.RemoveAll(drop => drop.Finished(animationTime));
        saveTimer += dt;
        var now = CurrentTime;
        UpdateBulkStorage(dt, now);
        if (page is Page.Manor or Page.Island or Page.MusicHall && !InIslandStory && !MusicMuted && !farmAudioSuspended && villageTheme != VillageAsset())
            PlayVillageMusic();
        UpdateManorAmbience(dt);
        if (page == Page.Manor && ballWipe == null) UpdateControls(dt);
        if (page == Page.Island || InStoreCamera && cameraOrigin == Page.Island) UpdateIsland(dt);
        UpdateOtherPages(dt);
        UpdateCandySounds(now);
        crowd.UpdateTilling(scene, Game, now);
        crowd.UpdateResidenceWorkers(scene, Game, now);
        Game.Update(dt, now);
        if (page == Page.Manor) PrepareMasonCommission(now);
        UpdateMineFlagOrder(now);
        if (!farmAudioSuspended) UpdateFlowerAppearance(now);
        lastCandyObservation = now.ToUnixTimeMilliseconds();
        if (InCandyResidentInfo && now.ToUnixTimeMilliseconds() >= inspectedCandy.EndsAt) page = Page.Manor;
        if (InConstructionInfo && CurrentConstruction(now) == null) CloseConstructionInfo();
        workRecall?.Update(Game);
        if (page != Page.Title && !farmAudioSuspended) Game.UpdateAchievements(dt);
        if (page == Page.Manor && !editing && !farmAudioSuspended && achievements.UpdateNotices(dt) is > 0 and var shownMedal)
            Game.ReadAchievement(shownMedal);
        if (ReadingCrop)
        {
            if (Game.GetPlot(fieldTile, now) is CropStage.Mature or CropStage.Withered or CropStage.Empty) CloseCropInfo();
            else if (now >= nextCropInfoUpdate) UpdateCropInfo(now);
        }
        ActivateStory();
        TryOpenLevelUp();
        TryPresentMainQuest();
        SynchronizeDialogControls();
        TryShowLoadedWiltWarning();
        UpdateTutorialPointer();
        UpdateMapResidents(now);
        levelWindow?.UpdateSound(animationTime, PlayFarmSound);
        if (savedRevision != Game.Revision && (saveTimer >= 2 || !StoringEditObjects) ||
            savedCandyPositionRevision != Game.CandyPositionRevision && saveTimer >= 10) SaveProgress();
    }

    protected override void OnActiveChanged(bool active)
    {
        lastCandyObservation = CurrentTime.ToUnixTimeMilliseconds();
        if (active)
        {
            Game?.ResumePlows(CurrentTime);
            Game?.ResumeResidenceWorkers(CurrentTime);
            remindersScheduledOnLeave = false;
            ReminderSink?.Replace([]);
        }
        else
        {
            CancelPagePreparation();
            store?.ResetPointer();
            island?.UpdateOfferShelf(false);
            bulkStoreSites.Clear();
            Game?.PausePlows(CurrentTime);
            Game?.SuspendResidenceWorkers(CurrentTime);
            Game?.SuspendFieldWorkers(CurrentTime);
            SaveProgress();
            ScheduleManorReminders();
        }
        farmAudioSuspended = !active;
        if (!active) farmSounds?.Pause();
        if (fishingAudio != null)
        {
            if (active) fishingAudio.Resume(); else fishingAudio.Pause();
        }
        if (boardAudio != null)
        {
            if (active) boardAudio.Resume(); else boardAudio.Pause();
        }
        if (divineAudio != null)
        {
            if (active) divineAudio.Resume(); else divineAudio.Pause();
        }
        if (washAudio != null)
        {
            if (active) washAudio.Resume(); else washAudio.Pause();
            if (!active) washMusic?.Value.Pause();
            else if (washMusic?.Value.IsPaused == true) washMusic.Value.Resume();
        }
    }

    protected override void OnResize() => UpdateSafeAreaLayout();

    protected override void OnSafeAreaChanged() => UpdateSafeAreaLayout();

    private void UpdateSafeAreaLayout()
    {
        RefreshViewport();
        if (UsesManorMapBackdrop && !UsesWesternShoreBackdrop && scene != null) camera = ClampCamera(camera);
        Rect view = ScreenViewport;
        Rect safe = ScreenControlsViewport;
        if (title != null)
        {
            title.Viewport = view;
            title.SafeViewport = safe;
        }
        hud?.LayoutVillage(safe);
        island?.SetMapViewport(view, safe);
        if (page == Page.Visits) visits.SetViewport(view, safe);
        if (page == Page.Shop) store.LayoutStore(Game);
        SynchronizeDialogControls();
    }

    private void ScheduleManorReminders()
    {
        if (ReminderSink == null || remindersScheduledOnLeave || Game == null || estate != Estate.Home ||
            page is Page.Title or Page.Island or Page.Visits || savedRevision != Game.Revision) return;
        ReminderSink.Replace(Game.PlanReminders(CurrentTime, NotificationMask)
            .Select(r => r with { Text = content.Text(r.Text) }).ToArray());
        remindersScheduledOnLeave = true;
    }

    public void OpenManorReminder(Tile? cropTile)
    {
        if (page == Page.Title) EnterManor();
        if (estate != Estate.Home || page is not (Page.Manor or Page.Campaign) ||
            cropTile is not {} tile || !Game.Map.Contains(tile) || Game.GetPlantId(tile) == 0) return;
        camera = ClampCamera(scene.Center(tile) - new Vector2(Width / 2, Height / 2));
    }

    protected override void OnDraw(DrawingContext graphics, double interpolation)
    {
        Rect view = ScreenViewport;
        bool fixedBoard = UsesFixedBoard;
        DrawingContext output = designCanvas;
        if (view != DesignViewport)
        {
            if (UsesManorMapBackdrop && !UsesWesternShoreBackdrop) camera = ClampCamera(camera);
            if (wideFrame == null || wideFrame.Width != view.Width || wideFrame.Height != view.Height)
            {
                wideFrame?.Dispose();
                wideFrame = Render.GraphicsDriver.CreateRenderTarget(view.Width, view.Height);
                wideCanvas = Render.CreateGraphics(wideFrame);
            }
            output = wideCanvas!;
            output.PushState();
            output.Translate(-view.X, -view.Y);
        }
        DrawingContext canvas = fixedBoard ? designCanvas : output;
        canvas.Clear(Color.Black);
        if (page == Page.Title)
            title.Draw(canvas, titleTime, options, notifications, hud, languagePreference);
        else if (ChoosingSeed || ReadingCrop) DrawField(canvas);
        else if (page == Page.LevelUp) levelWindow!.Draw(canvas, hud, content, animationTime, view);
        else if (InWiltWarning) DrawWiltWarning(canvas);
        else if (page == Page.Profile)
        {
            portraitBook.Draw(canvas, hud, animationTime, friends.Praises.Received, nicknameEditor != null);
            nicknameEditor?.Draw(canvas, hud);
        }
        else if (page is Page.Tasks or Page.Residents && workRecall?.IsOpen == true)
        {
            DrawScene(canvas, showFarmAmounts: true);
            hud.DrawVillage(canvas, ScreenControlsViewport, Game, portraits.DisplayNickname, storageMessage, CurrentTime,
                (g, bounds) => portraits.Draw(g, portraits.SelectedId, bounds, animationTime));
            achievements.DrawNotice(canvas, hud, content);
            workRecall.Draw(canvas, hud, Game, CurrentTime);
        }
        else if (!DrawOtherPage(canvas))
        {
            DrawScene(canvas, showFarmAmounts: page is Page.Manor or Page.Tasks);
            if (page == Page.ActivityCenter) activityCenter!.Draw(canvas,hud,Game,CurrentTime);
            else if (page == Page.Tasks)
                questBook!.Draw(canvas, hud, content, Game, CurrentTime, estate == Estate.Home);
            else
            {
                if (page == Page.Manor)
                {
                    DrawReclaimProceeds(canvas);
                }
                if (InManor && !stockOpen && !editing && ballWipe == null)
                    hud.DrawVillage(canvas, ScreenControlsViewport, Game, portraits.DisplayNickname, storageMessage, CurrentTime,
                        (g, bounds) => portraits.Draw(g, portraits.SelectedId, bounds, animationTime));
                if (page == Page.Manor) DrawEditControls(canvas);
                if (page == Page.Manor) DrawTutorialPointer(canvas, mapObject: false);
                if (page == Page.Manor) manorNotice?.Draw(canvas, hud, content);
                if (page == Page.Manor && !editing) achievements.DrawNotice(canvas, hud, content);
            }
        }
        upgradeDialog?.Draw(canvas, hud, content);
        if (InManor && ballWipe != null)
            ballWipe.Draw(canvas, (float)Math.Clamp((8.5 - (animationTime - ballWipeStarted)) / 1.5, 0, 1));
        if (shownPrompt != null || shownControls is ControlPage.DispatchQuest or ControlPage.RecallQuest or ControlPage.Divine or ControlPage.FreeShells ||
            shownControls == ControlPage.Title && title.UsesNativeNavigation)
            dialogControls!.Root.Draw(canvas);
        DrawMenuHints(canvas);
        if (view != DesignViewport)
        {
            if (fixedBoard)
            {
                DrawBoardSurround(output, view);
                output.ColorizeImages = false;
                output.DrawImage(FrameImage, 0, 0);
            }
            output.PopState();
        }
        PresentedFrameImage = view == DesignViewport ? FrameImage : wideFrame!;
        layout.Present(graphics, PresentedFrameImage);
        if (waitingForPageDraw) CancelPagePreparation();
        if (FrameLimit > 0 && ++drawCount >= FrameLimit) RequestExit();
    }

    protected override void OnDispose()
    {
        Input.EventReceived -= OnInput;
        CancelPagePreparation();
        CloseBallWipe();
        dialogControls?.Dispose();
        store?.DisposeControls();
        FinishNicknameEdit(false);
        if (page == Page.Painting) painting?.Cancel();
        try
        {
            Game?.SuspendResidenceWorkers(CurrentTime);
            Game?.SuspendFieldWorkers(CurrentTime);
            SaveProgress();
            ScheduleManorReminders();
        }
        finally
        {
            snow?.Dispose();
            night?.Dispose();
            island?.Dispose();
            visits?.Dispose();
            activityCenter?.Dispose();
            fishingAudio?.Dispose();
            cutFruitAudio?.Dispose();
            boardAudio?.Dispose();
            divineAudio?.Dispose();
            caribSound?.Dispose();
            washAudio?.Dispose();
            washMusic?.Dispose();
            painting?.Dispose();
            if (Game != null)
            {
                Game.ActionCompleted -= OnFarmAction;
                Game.QuestWorkersChanged -= OnQuestWorkforceChanged;
                Game.CouponHarvested -= OnCouponHarvested;
                Game.SeedBedPurchased -= OnPropertyPurchased;
                Game.SeedBedCompleted -= OnSeedBedCompleted;
                Game.FlowerHarvested -= OnFlowerHarvested;
                Game.CropHarvested -= OnCropHarvested;
                Game.BuildingPurchased -= OnPropertyPurchased;
                Game.BuildingCompleted -= OnBuildingCompleted;
                Game.HouseRemodeled -= OnHouseRemodeled;
                Game.ProductionCollected -= OnProductionCollected;
            }
            farmSounds?.Dispose();
            storyMusic?.Dispose();
            music?.Dispose();
            padSymbols?.Dispose();
        hud?.Dispose();
            cameraPhoto?.Dispose();
            content?.Dispose();
            wideFrame?.Dispose();
            FrameImage?.Dispose();
        }
    }
}
