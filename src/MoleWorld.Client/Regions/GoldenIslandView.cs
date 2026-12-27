using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Client.Animation;
using MoleWorld.Client.Profile;
using MoleWorld.Client.Scenery;
using MoleWorld.Client.Story;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView : IDisposable
{
    private readonly ManorContent content;
    private BirdFlock? birds;
    private readonly GoldenIslandGame game;
    private readonly Func<long> clock;
    private readonly ASpriteSheet actor;
    private readonly ResortSceneMotion motion;
    private readonly PlayerPortraits portraits;
    private readonly GoldenIslandStory story;
    private string lastStatus;
    private double messageUntil;
    private readonly record struct SceneProp(float Depth, IslandEditImage? Edit = null, ResortResident? Resident = null,
        LeisureWorker? Worker = null, (IslandEditTarget Target, IslandPet Pet)? Pet = null);
    private ASpriteSheet? shipSheet;
    private Vector2 camera;
    private const int width = ManorApp.Width, height = ManorApp.Height;
    private static readonly Rect DesignView = new(0, 0, width, height);
    private Rect mapViewport = DesignView;
    private Rect controlsViewport = DesignView;
    private bool follow = true;
    private bool boardFolded;
    private readonly VillageMenuMotion menuMotion = new();
    private int BottomButtonY => controlsViewport.Y + controlsViewport.Height - 104 + (int)Math.Round(104 * menuMotion.Slide);
    internal void WakeMenu() => menuMotion.Wake();
    private double animation;

    internal GoldenIslandView(ManorContent content, string? save, int manorExperience, Func<long> clock, PlayerPortraits portraits,
        StoryJournal journal, Action<int> playUi, FarmGame? account = null)
    {
        this.content = content;
        this.clock = clock;
        this.portraits = portraits;
        this.playUi = playUi;
        game = new(content.IslandMap, save, manorExperience, clock, account: account) { FormatMessage = content.Format };
        medalBook.SetIsland(game);
        story = new(game, journal, game.FirstOwnerVisit);
        branJournal = journal;
        actor = content.Actor("island_mole");
        motion = new(content, game);
        lastStatus = game.Status;
        Center();
        if (!IsReadingStory && !game.FirstOwnerVisit) automaticOffer = game.BranQuestId;
        if (!IsReadingStory) UpdateBranQuest();
    }

    private bool wantsExit, openFriendsOnExit;

    internal bool TakeExitRequest(out bool friends)
    {
        bool requested = wantsExit;
        friends = openFriendsOnExit;
        wantsExit = openFriendsOnExit = false;
        return requested;
    }
    internal bool IsReadingStory => story.IsReading;
    internal void StoryKey(KeyCode key) => story.Key(key);
    internal void RefreshStory()
    {
        story.Refresh();
        if(story.IsReading && InRestaurant) {InRestaurant=false;houseDialog=null;}
        if (!story.IsReading) UpdateBranQuest();
    }
    internal string ExportSave() => game.ExportSave();
    internal bool ShowingMap => !IsReadingStory && !HasIslandEditor && !InCafe && !InIslandStore && !InMedalBook &&
        !InShipWindow && !InOnlineRewards && !InBranQuest && !ledgerOpen && !dailyOpen && !InApartment && !InRestaurant &&
        !InShellTreeWindow && !InShellTreeNotice && !InDecorConstruction && !InWashRoomBuilding && openShop == null;
    internal bool CanPresentLevelUp => ShowingMap && !IsPlacingOnIsland && !game.Walking;
    internal Rect Viewport => mapViewport;
    internal Vector2 ViewportCenter => ViewportPoint(.5f);
    private int SidePanelOffset => controlsViewport.X + controlsViewport.Width - width;
    private Rect IslandFriends => new(controlsViewport.X + 15, BottomButtonY, 129, 104);
    // NewSceneVillageMenuLayer.init puts the free sign 1.28 button heights above the lower edge.
    internal Rect BuildSign => LedgerButton;
    internal Rect FreeShellSign => new(LedgerButton.X, controlsViewport.Y + controlsViewport.Height - 185 +
        (int)Math.Round(208 * menuMotion.Slide), 129, 104);
    private static readonly Rect Locate = new(IpadUi.Userinfo.X, 768-IpadUi.Userinfo.Y+140,165,49);
    private long Now() => clock();

    private Rect UnlockedArea()
    {
        var bounds = game.Visible;
        return new(bounds[0], bounds[1], bounds[2] - bounds[0], bounds[3] - bounds[1]);
    }

    private Rect VisibleTerrain(Rect view)
    {
        var terrain = UnlockedArea();
        terrain.X -= (int)camera.X;
        terrain.Y -= (int)camera.Y;
        return terrain.Intersection(view);
    }

    private void ClampCamera() => camera = ManorApp.ClampToMapViewport(camera, Viewport, UnlockedArea());

    internal void SetMapViewport(Rect view, Rect? safeArea = null)
    {
        Rect controls = safeArea ?? view;
        if (controlsViewport != controls)
        {
            controlsViewport = controls;
            islandGoods.SetInputXOffset(SidePanelOffset);
            warehouseStock.SetInputXOffset(SidePanelOffset);
            ResizeIslandOffers();
        }

        if (mapViewport == view) return;
        mapViewport = view;
        if (follow) Center(); else ClampCamera();
    }

    private Rect AtTopLeft(Rect bounds)
    {
        Rect view = controlsViewport;
        bounds.X += view.X;
        bounds.Y += view.Y + menuMotion.BoardOffset;
        return bounds;
    }

    private Vector2 ViewportPoint(float heightRatio) =>
        new(Viewport.X + Viewport.Width * .5f, Viewport.Y + Viewport.Height * heightRatio);

    private void Center() => CenterOn(game.Position, .53f);

    private void CenterOn(Vector2 world, float heightRatio = .5f)
    {
        camera = world - ViewportPoint(heightRatio);
        ClampCamera();
    }

    internal void Pan(int dx, int dy)
    {
        if (!ShowingMap && (!editMode || editNotice != null || InIslandWarehouse)) return;
        PanCameraWorld(new Vector2(dx, dy));
    }

    internal ManorListScroll? ActiveList => InIslandStore ? ActiveOfferList : InCafe ? ActiveCafeList :
        InIslandWarehouse ? ActiveWarehouseList : openShop != null ? ActiveGoodsList : MedalList;

    internal void PanCameraWorld(Vector2 delta)
    {
        follow = false;
        camera -= delta;
        ClampCamera();
    }

    internal void Update(double seconds, bool active = true, bool resting = true)
    {
        animation += seconds;
        if (active)
        {
            game.AdvanceOnlineTime(seconds);
            menuMotion.Update(seconds, resting && ShowingMap && !IsPlacingOnIsland);
        }

        if (IsReadingStory) return;
        long now = Now();
        bool updatingShop = openShop?.JobReady > 0;
        game.AdvanceConstruction(seconds);
        game.AdvanceTimers(now);
        if (updatingShop && (openShop!.JobReady == 0 || openShop.SaleFinished)) DismissShop();
        if (inspectedConstruction is { } worksite && worksite.ReadyAt <= now) DismissConstruction();
        UpdateMedalNotices(seconds);
        game.Step(seconds);
        UpdateIslandLeisure(Math.Clamp(seconds, 0, 1));
        UpdateIslandPets(Math.Clamp(seconds, 0, 1));
        PruneDecorPlayback();
        foreach (var resident in motion.Residents)
        {
            resident.Step(game, seconds);
            resident.PromptStarted = HasNpcPrompt(resident.Id) ? resident.PromptStarted ?? animation : null;
        }
        if (game.Status != lastStatus)
        {
            lastStatus = game.Status;
            messageUntil = animation+4;
        }
        if (follow) Center();
        RefreshStory();
    }

    internal void ToggleIslandPlanting()
    {
        if (ledgerOpen || dailyOpen) return;
        if (game.PendingShipGift!=0 || game.PendingBuild!=null || game.PendingDecor!=null) game.CancelPlacement();
        else game.TogglePlanting();
    }

    internal void LocateResident() { follow = true; Center(); }

    internal void Click(Vector2 click)
    {
        if (!ManorHud.Inside(Viewport, click)) return;
        if (IsReadingStory)
        {
            if (ManorHud.Inside(DesignView, click)) story.Tap(click);
            return;
        }
        if (InBranQuest) return;
        if (InIslandStore) { TapIslandStore(click); return; }
        if (InShellTreeWindow || InShellTreeNotice || InDecorConstruction || InWashRoomBuilding) return;
        if (InCafe) { TapCafe(click); return; }
        if (warehousePage!=IslandWarehousePage.Closed) { TapWarehouse(click); return; }
        if (editMode) { TapIslandEdit(click); return; }
        if (InShipWindow || InOnlineRewards || InRestaurant || InApartment) return;
        if (openShop != null) { TapIslandShop(click); return; }
        if (MedalTap(click)) return;
        if (dailyOpen || ledgerOpen) return;
        var world = click + camera;
        if (!ManorHud.Inside(UnlockedArea(), world)) return;
        var plane = game.Map.Plane;
        if (ManorHud.Inside(new(plane.X,plane.Y,plane.W,plane.H),world)) { wantsExit = true; return; }
        follow = true;
        if (!IsPlacingOnIsland)
        {
            long now=Now();
            if (TapDecorProductionFlag(click, now)) return;
            if (TapWashRoomFlag(click, now)) return;
            if (TapShellTreeFlag(click, now)) return;
            if(TapHouseFlag(click,now))return;
            foreach(var shop in game.State.Shops)
                if(shop.CanCollect(now) && ManorHud.Inside(ShopFlagAt(shop),click))
                {
                    CollectSale(shop,now);return;
                }
            if (TapDock(click,world) || TapCafeFlag(click)) return;
            var target = game.Buildings.Where(o => ManorHud.Inside(new(o.Left,o.Top,o.Width,o.Height),world))
                .MaxBy(o=>o.Depth);
            var npc = motion.Residents.Where(r => motion.ResidentPose(r, animation).Hit(r.Position, world)).MaxBy(r => r.Position.Y);
            float otherDepth = Math.Max(target?.Depth ?? float.MinValue, npc?.Position.Y ?? float.MinValue);
            IslandPet? hitPet = null;
            IslandEditTarget hitPetTarget = default;
            foreach (var (petTarget, pet) in islandPets)
            {
                if (pet.Walker.Position.Y < otherDepth || !IslandPetHit(petTarget, pet, world)) continue;
                otherDepth = pet.Walker.Position.Y;
                hitPet = pet;
                hitPetTarget = petTarget;
            }
            if (TapDecorBody(world, now, otherDepth)) return;
            if (TapShellTreeBody(world, now, otherDepth) || TapDecorConstruction(world, now, otherDepth)) return;
            if (hitPet != null && TouchIslandPet(hitPetTarget, hitPet, now)) return;
            if (npc != null && (target == null || npc.Position.Y >= target.Depth))
            {
                if (!TryOpenNpcInteraction(npc.Id)) motion.Greet(npc);
                return;
            }
            if (TapCafeBuilding(world,target)) return;
            if (TapIslandWarehouseBody(world,target)) return;
            if (target != null)
            {
                if (target.Id == 30001) OpenApartment();
                else if(target.Id == 30002) { playUi(30002); OpenRestaurant(now); }
                else if (game.State.Shops.FirstOrDefault(shop => shop.Site == new IslandTile(target.X,target.Y)) is {} shop)
                    OpenMapShop(shop);
                else game.ToBuilding(target, Now);
                return;
            }
        }
        game.ToPoint(world);
    }

    internal void DrawCameraWorld(DrawingContext g, ManorHud hud) => Draw(g, hud, Viewport, cameraOnly: true);

    private void BeginSidePanel(DrawingContext g, int backgroundLeft)
    {
        g.PushState();
        g.Translate(SidePanelOffset, 0);
        g.ColorizeImages = false;
        g.Color = new Color(239, 170, 66);
        g.FillRect(backgroundLeft, Viewport.Y, width - backgroundLeft, Viewport.Height);
    }

    internal void Draw(DrawingContext g, ManorHud hud, Rect view, bool cameraOnly = false)
    {
        if (follow) Center(); else ClampCamera();
        if (!cameraOnly && IsReadingStory)
        {
            ManorHud.ShadeViewport(g, new Color(0, 0, 0, 255));
            story.Draw(g, hud, content);
            return;
        }
        if (!cameraOnly && InIslandStore) { DrawIslandStore(g, hud); return; }
        long now = Now();
        Rect terrain = VisibleTerrain(view);
        using (var target = BeginIslandWorld(view, now))
        {
            List<SceneProp> props;
            using (var layer = target == null ? default : islandNight!.BorrowGraphics(target))
            {
                var world = target == null ? g : layer.Graphics;
                if (target != null) world.Translate(-view.X, -view.Y);
                props = DrawIslandScene(world, view, terrain, cameraOnly);
            }
            if (target != null) FinishIslandWorld(g, target.Image, view, terrain, props);
        }
        g.PushState();
        g.ClipRect(terrain);
        if (!editMode || cameraOnly)
        {
            if (game.State.HasBirds) (birds ??= new(Random.Shared)).Draw(g, content, camera, view, animation);
            DrawShopFlags(g,now);
            DrawRestaurantFlag(g,now);
            DrawShipFlag(g, terrain);
            DrawCafeFlag(g, terrain);
            DrawShellTreeFlag(g, now);
            DrawDecorProductionFlags(g, now);
            DrawWashRoomFlag(g, now);
            DrawIslandOutput(g);
            DrawShellTreeOutput(g);
        }
        g.PopState();
        if (editMode && !cameraOnly)
        {
            DrawIslandEdit(g,hud,terrain);
            if (InBranQuest) DrawBranQuest(g, hud);
            return;
        }
        if (cameraOnly) return;
        if (InShellTreeWindow) { DrawShellTreeWindow(g,hud); return; }
        if (InDecorConstruction) { DrawDecorConstruction(g,hud); return; }
        if (InWashRoomBuilding) { DrawWashRoomBuilding(g, hud, now); return; }
        if (InCafe) { DrawCafe(g,hud); return; }
        if (warehousePage!=IslandWarehousePage.Closed) { DrawIslandWarehouse(g,hud); return; }
        if (InBranQuest) { DrawBranQuest(g, hud); return; }
        if (InRestaurant) { DrawRestaurant(g,hud); return; }
        if (openShop != null) { DrawIslandShop(g,hud); return; }
        if (dailyOpen) { DrawIslandDaily(g, hud); return; }
        if (InMedalBook) { medalBook.DrawIsland(g,hud,content,game); return; }

        int xp = game.TotalExperience;
        if (boardFolded)
        {
            var handle = AtTopLeft(ManorHud.UserBoardHandle(true));
            g.DrawImage(content.Picture("HomeFold"), handle.X, handle.Y);
        }
        else
        {
            g.PushState();
            g.Translate(controlsViewport.X, controlsViewport.Y + menuMotion.BoardOffset);
            hud.DrawUserBoard(g, portraits.DisplayNickname, 0, game.Level, xp, game.State.Coins, game.State.Potatoes,
                game.AvailableStaff, game.State.Staff, true);
            portraits.Draw(g, portraits.SelectedId, ManorHud.BoardPortrait, animation);
            g.PopState();
        }
        if (CanShowMedals) g.DrawImage(content.Picture("HomeAchievements"),MedalRibbon.X,MedalRibbon.Y);
        if (!IsPlacingOnIsland)
        {
            hud.DrawBoostClocks(g, controlsViewport, game.State.GoldCardUntil - now, game.State.XpCardUntil - now, menuMotion.Slide, island: true);
            DrawOnlineGift(g);
            g.DrawImage(content.Picture("HudFriends"), IslandFriends.X, IslandFriends.Y);
            if (RequestFreeShells != null)
                g.DrawImage(content.Picture("HomeFreeShells"), FreeShellSign.X, FreeShellSign.Y);
        }
        g.DrawImage(content.Picture(IsPlacingOnIsland ? "HudEditDone" : "HudBuild"), LedgerButton.X, LedgerButton.Y);
        if (!InApartment && !InShipWindow && !InOnlineRewards && animation < messageUntil)
        {
            var paper = content.Picture("HudMessagePaper");
            int x = view.X + (view.Width - paper.Width) / 2, y = view.Y + view.Height - paper.Height - 8;
            g.DrawImage(paper,x,y);
            hud.Wrap(g, game.Status, new(x+10,y+8,paper.Width-20,paper.Height-14), 16, ManorHud.Ink);
        }
        if (CanShowMedals) medalBook.DrawNotice(g,hud,content);
        if (ledgerOpen) DrawLedger(g,hud);
        if (InApartment) DrawApartment(g,hud);
        if (InShipWindow) DrawShipWindow(g,hud);
        if (InOnlineRewards) DrawOnlineRewards(g,hud);
        if (InShellTreeNotice) DrawShellTreeNotice(g,hud);
    }

    private List<SceneProp> DrawIslandScene(DrawingContext g, Rect view, Rect terrain, bool cameraOnly)
    {
        var map = game.Map;
        g.Color = new Color(83,175,203);
        g.FillRect(view);
        g.PushState();
        g.ClipRect(terrain);
        foreach (var patch in map.Terrain) Patch(g,patch,terrain);
        motion.DrawCoast(g, camera, animation);
        if (game.State.Expansion==4) DrawShip(g, terrain);

        var props = new List<SceneProp> { new(game.Position.Y) };
        foreach (var resident in motion.Residents) props.Add(new(resident.Position.Y, Resident:resident));
        if (!editMode || cameraOnly)
        {
            foreach (var worker in islandWorkers) props.Add(new(IslandWorkerDepth(worker), Worker: worker));
            foreach (var pet in islandPets) props.Add(new(pet.Value.Walker.Position.Y, Pet: (pet.Key, pet.Value)));
        }
        foreach (var e in MapEditImages())
            if (editSource != IslandEditSource.Map || editImage?.Target != e.Target) props.Add(new(e.Depth, Edit:e));
        foreach (var prop in props.OrderBy(p => p.Depth))
        {
            if (prop.Resident != null)
            {
                var pose = motion.ResidentPose(prop.Resident, animation);
                pose.Draw(g, prop.Resident.Position - camera);
                if (!editMode && !game.Planting && game.PendingBuild == null && game.PendingDecor == null)
                    DrawIslandNpcPrompt(g, prop.Resident, pose);
            }
            else if (prop.Worker is {} worker) DrawIslandWorker(g, worker);
            else if (prop.Pet is {} pet) DrawIslandPet(g, pet.Target, pet.Pet);
            else if (prop.Edit is {} e) DrawEditObject(g,e,e.Target.Site,e.Flipped, cameraOnly);
            else DrawActor(g);
        }
        g.PopState();
        return props;
    }

    private void DrawActor(DrawingContext g)
    {
        var pos = game.Position-camera;
        int action = game.Walking ? (game.BackFacing ? MoleActions.WalkBack : MoleActions.WalkFront)
            : (game.BackFacing ? MoleActions.IdleBack : MoleActions.IdleFront);
        actor.Draw(g,action,animation,pos.X,pos.Y,1,game.Flip);
    }

    private void Patch(DrawingContext g, IslandPatch patch, Rect terrain)
    {
        Rect bounds = new(patch.X - (int)camera.X, patch.Y - (int)camera.Y, patch.W, patch.H);
        if (!terrain.Intersects(bounds)) return;
        g.DrawImage(content.IslandTerrain.Get(patch.Art), bounds.X, bounds.Y);
    }

    private void DrawArt(DrawingContext g, string art, int x, int y)
    {
        Image image = content.Picture(art);
        g.DrawImage(image,x-(int)camera.X,y-(int)camera.Y);
    }
}
