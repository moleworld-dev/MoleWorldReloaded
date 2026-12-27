using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private BedView[]? orderedSites;
    private ManorScene? orderedScene;
    private long siteLayoutRevision;
    private FarmGame? orderedGame;
    private readonly Dictionary<Tile,double> buildingAnimationStarts = [];
    private double manorAnimationStart;
    private Scenery.ManorNight? night;
    private Scenery.ManorHouseSmoke? houseSmoke;
    private bool NightScene => night?.Active == true;
    internal (int Count, Vector2 Origin)? DecorationAtmosphereAt(Tile site) => scenery.DecorationAtmosphereAt(site);
    private sealed class FlowerPicture(int plant)
    {
        internal readonly int Plant = plant;
        internal int Phase = -2, DisplayId = plant, Job;
    }
    private readonly Dictionary<Tile,FlowerPicture> flowerPictures = [];
    private readonly List<(Tile Site, FlowerPicture Picture)> retiredFlowers = [];
    private FarmGame? flowerPictureEstate;
    private long flowerPictureRevision = -1;

    private void UpdateFlowerAppearance(DateTimeOffset now)
    {
        if (flowerPictureEstate != Game)
        {
            flowerPictures.Clear();
            flowerPictureEstate = Game;
            flowerPictureRevision = -1;
        }
        if (flowerPictureRevision != Game.Revision)
        {
            retiredFlowers.Clear();
            foreach (var (tile, picture) in flowerPictures)
                if (Game.GetPlantId(tile) != picture.Plant) retiredFlowers.Add((tile, picture));
            foreach (var (old, _) in retiredFlowers)
            {
                flowerPictures.Remove(old);
                ObserveFlowerFlag(old, 0, 0);
            }
            foreach (var tile in Game.PlantedTiles)
            {
                if (flowerPictures.ContainsKey(tile)) continue;
                int id = Game.GetPlantId(tile);
                if (ManorCatalog.Default.FindItem(id) is not { Type: 26 } seed || seed.Field("day_night_tag") <= 100) continue;
                // Editing a planted flower bed moves the existing sprite with its resident order.
                FlowerPicture? moved = null;
                if (Game.FieldWorkers.TryGetValue(tile, out var order))
                    foreach (var (_, old) in retiredFlowers)
                        if (old.Plant == id && old.Job == order.Key) { moved = old; break; }
                flowerPictures.Add(tile, moved ?? new FlowerPicture(id));
            }
            flowerPictureRevision = Game.Revision;
        }
        foreach (var (tile, picture) in flowerPictures)
        {
            var (id, phase) = Game.GetFlowerFrame(tile, now);
            var order = Game.FieldWorkers.GetValueOrDefault(tile);
            int job = order?.Key ?? 0;
            bool preview = order != null && now.ToUnixTimeMilliseconds() < order.GrowsAt;
            int drawPhase = preview ? -1 : phase;
            // CropFrame applies a night texture when creating phase 3 or the pre-arrival preview.
            // CommonEffectController.changeFrame subsequently redraws only phases 4 and 5.
            if (drawPhase != picture.Phase || job != picture.Job || drawPhase is not (-1 or 3))
                picture.DisplayId = preview ? Game.DisplayPlantId(ManorCatalog.Default.FindItem(picture.Plant)!, now) : id;
            picture.Job = job;
            picture.Phase = drawPhase;
            ObserveFlowerFlag(tile, phase, picture.DisplayId);
        }
    }

    private BedView[] VisibleSites()
    {
        if (orderedSites != null && orderedScene == scene && orderedGame == Game && siteLayoutRevision == Game.LayoutRevision) return orderedSites;
        RefreshTumblerMotions();
        houseSmoke?.Prune(Game);
        if (cinemaEstate != null && (cinemaEstate != Game || Game.OwnedCount(OpenAirCinemaId) == 0))
            cinemaEstate = null;
        var additions = Game.FreeSites.Select(tile =>
        {
            Vector2 point = scene.Center(tile);
            return new BedView(tile, point + new Vector2(0, scene.TileHeight * .5f), point.Y);
        });
        orderedScene = scene;
        orderedGame = Game;
        siteLayoutRevision = Game.LayoutRevision;
        orderedSites = scene.Beds.Concat(additions).Select(site =>
        {
            if (ManorCatalog.Default.FindItem(Game.GetStructureId(site.Tile)) is not {} item) return site;
            float centerY = site.Foot.Y - scene.TileHeight * .5f;
            float depth = centerY - scene.TileHeight * .25f * (Math.Max(1, item.SizeX) + Math.Max(1, item.SizeY) - 2);
            return site with { Depth = depth };
        }).OrderBy(site => site.Depth).ToArray();
        scene.UpdateCrossingDepths(Game, orderedSites);
        return orderedSites;
    }

    private bool UsesManorMapBackdrop => page switch
    {
        Page.Vip => vipTutorialPage == 0,
        Page.Camera => cameraOrigin != Page.Island,
        Page.Manor or Page.Tasks or Page.Story or Page.Campaign or Page.Achievements or
            Page.ActivityCenter or Page.Residents or Page.FieldSeeds or Page.FieldInfo or Page.WiltWarning or
            Page.LeleGift or Page.ConstructionInfo or Page.WaterTower or Page.Coupons or Page.HouseRemodel or
            Page.MusicHall or Page.BuildingInfo or Page.Oscar or Page.PutiHelp or Page.CandyResidentInfo or Page.ArcadeRoom or Page.Caribbean or
            Page.Games or Page.Travel => true,
        _ => false
    };

    private void DrawManorHud(DrawingContext g) =>
        hud.DrawVillage(g, SafeUiViewport(MapViewport), Game, portraits.DisplayNickname, storageMessage, CurrentTime,
            (canvas, bounds) => portraits.Draw(canvas, portraits.SelectedId, bounds, animationTime));

    private int ManorSidePaneOffset
    {
        get { Rect view = SafeUiViewport(MapViewport); return view.X + view.Width - Width; }
    }

    private Rect AtManorSidePane(Rect bounds)
    {
        bounds.X += ManorSidePaneOffset;
        return bounds;
    }

    private void BeginManorSidePane(DrawingContext g, int left)
    {
        Rect view = MapViewport;
        g.PushState();
        g.Translate(ManorSidePaneOffset, 0);
        g.Color = new Color(239, 170, 66);
        g.FillRect(left, view.Y, Width - left, view.Height);
    }

    private void DrawScene(DrawingContext g, bool showFarmAmounts = false)
    {
        if (!farmAudioSuspended && (flowerPictureEstate != Game || flowerPictureRevision != Game.Revision))
            UpdateFlowerAppearance(CurrentTime);
        int stage = NightEffectsEnabled ? Scenery.ManorNight.Stage(CurrentTime) : -1;
        if (stage >= 0) night ??= new(content, Resources, Render);
        night?.Begin(stage,animationTime);
        Rect view = WorldViewport;
        if (ManorZoom == 1)
        {
            DrawSceneLayers(g, view, showFarmAmounts);
            return;
        }

        // Round to the same allocation buckets used before, without retaining the largest zoom.
        using var zoom = Render.BorrowRenderTarget((view.Width + 127) & ~127, (view.Height + 127) & ~127);
        using (var layer = Render.BorrowGraphics(zoom.Image))
        {
            var canvas = layer.Graphics;
            canvas.Clear(Color.Transparent);
            canvas.Translate(-view.X, -view.Y);
            canvas.ClipRect(view);
            DrawSceneLayers(canvas, view, showFarmAmounts);
        }
        g.DrawImage(zoom.Image, MapViewport, new(0, 0, view.Width, view.Height));
    }

    private void DrawSceneLayers(DrawingContext g, Rect view, bool showFarmAmounts)
    {
        Rect mapBounds = UsesWesternShoreBackdrop ? view : VisibleMapBounds();
        using (var target = NightScene ? night!.BorrowWorld(view) : null)
        {
            using (var layer = target == null ? default : Render.BorrowGraphics(target.Image))
            {
                var world = target == null ? g : layer.Graphics;
                if (target != null)
                {
                    world.Clear(Color.Transparent);
                    world.Translate(-view.X, -view.Y);
                }
                world.PushState();
                // curVisibleArea constrains panning and placement. The initial iPad origin
                // still shows 62 pixels of scenery past the eastern limit (0x338b8, 0x35058).
                world.ClipRect(view);
                DrawWorld(world, mapBounds);
                if (showFarmAmounts) DrawFarmAmounts(world);
                if (editing && placing && !stockOpen && PlacementItem() is {} draftItem && FarmGame.IsCrossing(draftItem.Id))
                    DrawCrossingGuides(world, draftItem);
                if (NightScene && editing && placing && !stockOpen && selected is {} tile && PlacementItem() is {} item)
                    DrawEditDraft(world,tile,item);
                world.PopState();
            }
            if (target != null) night!.Finish(g, target.Image, camera, scene.PixelHeight, view, view);
        }
        if (page == Page.Manor)
        {
            DrawMapKeyboardFocus(g);
            if (editing && placing && !stockOpen && selected is {} front && PlacementItem() is {} placement)
                DrawPlacementPreview(g, front, placement);
        }
    }

    private void DrawWorld(DrawingContext g, Rect mapBounds)
    {
        scenery.UpdatePlacedInteractions(Game);
        g.Clear(UsesManorMapBackdrop && !UsesWesternShoreBackdrop && estate == Estate.Home
            ? new Color(74, 166, 57) : new Color(143, 187, 84));
        if (UsesWesternShoreBackdrop && mapBounds.X < 0)
        {
            // The original coast meets open water at world x=0.
            g.Color = new Color(83, 175, 203);
            g.FillRect(mapBounds.X, mapBounds.Y, -mapBounds.X, mapBounds.Height);
        }
        foreach (var item in scene.Background) DrawSprite(g, item);
        scenery.DrawWater(g, camera, WorldViewport, animationTime);
        if (Game.OwnedCount(FarmGame.FishId) != 0) scenery.DrawFish(g, camera, animationTime);
        foreach (var item in scene.Ground) DrawSprite(g, item);
        foreach (var road in VisibleSites())
            if (ManorCatalog.Default.FindItem(Game.GetStructureId(road.Tile))?.Type == 4)
                DrawBed(g, road, CurrentTime, roadLayer: true);
        DrawRanchBoundary(g);
        if (!InStoreCamera && !editing && selected is {} target) Outline(g, target, new Color(255, 251, 165));
        if (HighlightingRoads)
            foreach (var road in VisibleSites())
                if (ManorCatalog.Default.FindItem(Game.GetStructureId(road.Tile)) is { Type: 4 } path)
                    foreach (var tile in Game.Map.Footprint(road.Tile,path,Game.IsFlipped(road.Tile))) Outline(g,tile,new Color(0,255,255));

        var sites = VisibleSites();
        crowd.BeginFrame(scene, Game, animationTime, CurrentTime, content, sites, actor, editing && placing ? movingStructure : null,
            showMasonPrompt: Game.WitheredCropCount(CurrentTime) > 0 || estate == Estate.Home && Game.CurrentDailyQuest != null,
            showHomeNpcs: estate == Estate.Home, dispatchFood: page == Page.Manor && !editing && !farmAudioSuspended,
            foodSound: PlayFarmSound, foodReward: OnYaliFoodEaten, showOscarPrompt: estate == Estate.Home && OscarHasGoods());
        int bedIndex = 0;
        var now = CurrentTime;
        // Interleave characters and crops with the original objects' projected depths.
        foreach (var item in scene.Objects)
        {
            while (bedIndex < sites.Length && sites[bedIndex].Depth <= item.Depth)
            {
                var bed = sites[bedIndex++];
                crowd.DrawThrough(g, actor, camera, mapBounds, bed.Depth);
                DrawBed(g, bed, now);
            }
            crowd.DrawThrough(g, actor, camera, mapBounds, item.Depth);
            if (item.ObjectId != FarmGame.FirstBridgeId ||
                scene.FirstBridge is {} bridge && Game.GetLand(bridge.Front) == LandStage.Ready)
                DrawSprite(g, item);
        }
        while (bedIndex < sites.Length)
        {
            var bed = sites[bedIndex++];
            crowd.DrawThrough(g, actor, camera, mapBounds, bed.Depth);
            DrawBed(g, bed, now);
        }
        crowd.DrawThrough(g, actor, camera, mapBounds, float.PositiveInfinity);
        // CouponAnimation joins the village at 0x10007, below flags, harvest numbers and night lighting.
        if (page == Page.Manor || page == Page.Tasks)
            DrawCouponDrops(g, giftsOnly: page == Page.Tasks && !questBook!.RecallPromptOpen);
        PruneMapPrompts(now);
        foreach (var site in sites)
            if (editing || stockOpen || tutorialPointer?.Site == site.Tile) continue;
            else if (Game.GetStructureId(site.Tile) == FarmGame.WaterTowerId) DrawWaterTowerFlag(g, site.Tile);
            else if (ShowsOutputFlag(site.Tile, now)) DrawProductionFlag(g, site);
            else if (PreviousBatchPlant(site.Tile) is {} plant) { if (plant > 0) DrawCropFlag(g, site, plant); }
            else if (Game.GetPlot(site.Tile, now) == CropStage.Mature) DrawCropFlag(g, site);
            else if (cropFlags.Count > 0) cropFlags.Remove(site.Tile);
        if (!editing && !stockOpen && Game.Level >= 3)
            foreach (var site in sites)
                if (IsArcadeFlagVisible(site.Tile, now)) DrawArcadeFlag(g, site);
        DrawCandyExperience(g);
        DrawTutorialPointer(g, mapObject: true);
        crowd.DrawPrincessRewards(g, hud, camera);
        crowd.DrawPetRewards(g, hud, camera);
        crowd.DrawBallFlights(g, content, camera);
        if (Game.OwnedCount(FarmGame.BirdsId) != 0) scenery.DrawBirds(g, camera, mapBounds, animationTime);
        snow?.Draw(g, camera.X, mapBounds.Y);
        DrawFireworks(g);
    }

    private void DrawSprite(DrawingContext g, SceneSprite sprite) =>
        scenery.DrawSnapshot(g, sprite, camera, WorldViewport, animationTime, night);

    private void DrawBed(DrawingContext g, BedView bed, DateTimeOffset now, bool roadLayer = false, bool draft = false)
    {
        if (!draft && editing && placing && movingStructure == bed.Tile) return;
        var land = Game.GetLand(bed.Tile);
        if (land == LandStage.Unopened)
        {
            if (bed.Original is {} original && !Game.IsVacatedSlot(bed.Tile)) DrawSprite(g, original.Sprite);
            return;
        }
        Vector2 foot = bed.Foot - camera;
        int structure = Game.GetStructureId(bed.Tile);
        bool cinema = structure == OpenAirCinemaId;
        int horizontalMargin = cinema ? 200 : 120;
        int topMargin = cinema || structure == FarmGame.WaterTowerId || FarmGame.IsResidentCopter(structure) ? 257 : 160;
        Rect view = WorldViewport;
        int right = view.X + view.Width, bottom = view.Y + view.Height;
        if (foot.X < view.X - horizontalMargin || foot.X > right + horizontalMargin ||
            foot.Y < view.Y - 30 || foot.Y > bottom + topMargin)
        {
            // Tall buildings and their clocks can still be visible when the front tile is off screen.
            if (!(FarmGame.UsesBuildingWorker(structure) || FarmGame.IsCrossing(structure) || structure == FarmGame.VacationSpringId) ||
                content.Catalog.Structure(structure, Game.GetUpgradeLevel(bed.Tile)) is not {} body ||
                foot.X < view.X - body.Source.Width || foot.X > right + body.Source.Width || foot.Y < view.Y - 30 ||
                foot.Y > bottom + body.Source.Height + 64) return;
        }
        const float scale = 1;
        if (land == LandStage.Building)
        {
            var item = ManorCatalog.Default.FindItem(Game.GetStructureId(bed.Tile));
            if (item == null) return;
            if (FarmGame.IsCrossing(item.Id))
            {
                var appearance = Game.GetCrossingAppearance(bed.Tile, now);
                var texture = appearance == CrossingAppearance.Worksite ? content.Catalog.Worksite(item, 0) : content.Catalog.World(item.Id);
                if (texture is {} crossing)
                {
                    bool mirrored = draft ? placementFlipped : Game.IsFlipped(bed.Tile);
                    var screen = StructureBounds(crossing, foot, BuildingAnchor(item), mirrored);
                    g.PushState();
                    g.ColorizeImages = appearance == CrossingAppearance.Preview;
                    if (appearance == CrossingAppearance.Preview) g.Color = new Color(255,255,255,100);
                    g.DrawImageMirror(content.Picture(crossing.Id),screen,crossing.Source,mirrored);
                    g.PopState();
                }
                return;
            }
            if (FarmGame.IsSeedBed(item.Id) && content.Catalog.Structure(item.Id, 0) is {} soil)
            {
                DrawAtFoot(g, soil, foot, 1f, Game.IsFlipped(bed.Tile));
                crowd.DrawTillingClock(g, bed.Tile, foot, soil.Source.Height, now);
                return;
            }
            if (Game.ResidenceWorkers.TryGetValue(bed.Tile, out var residence) &&
                now.ToUnixTimeMilliseconds() < residence.StartedAt &&
                content.Catalog.Structure(item.Id, Game.GetUpgradeLevel(bed.Tile)) is {} buildingPreview)
            {
                bool mirrored = draft ? placementFlipped : Game.IsFlipped(bed.Tile);
                g.PushState();
                g.ColorizeImages = true;
                g.Color = new Color(255,255,255,100);
                var clock = DrawBuildingPreview(g, item, buildingPreview, foot, mirrored);
                g.PopState();
                crowd.DrawResidenceClock(g, bed.Tile, clock.Base, clock.ParentHeight, now);
                return;
            }
            if (residence?.RestoredFinalFrame == true)
            {
                // None of the 55 two-phase goods has the <id>_0 frame requested on this restore tick.
                // Static sprites retain their base. ASprite parents already removed their children.
                if (item.Field("rest_place") != 4 && content.Catalog.World(item.Id) is {} retained)
                {
                    bool mirrored = draft ? placementFlipped : Game.IsFlipped(bed.Tile);
                    g.DrawImageMirror(content.Picture(retained.Id), StructureBounds(retained, foot, BuildingAnchor(item), mirrored),
                        retained.Source, mirrored);
                }
                return;
            }
            var quote = Game.GetConstructionQuote(bed.Tile,now);
            int? progress = quote?.ProgressPercent ?? residence?.QuickWorksiteProgress;
            var art = progress.HasValue ? content.Catalog.Worksite(item,progress.Value) : content.Catalog.World(item.Id);
            if (art is {} frame)
            {
                // Building.setTexture:phase: creates a separate bottom-centered, unflipped
                // sprite inside ASprite buildings. Frame swaps on ordinary sprites retain the flip.
                bool child = item.Field("rest_place") == 4 && progress.HasValue;
                bool flipped = !child && Game.IsFlipped(bed.Tile);
                Rect screen = StructureBounds(frame,foot,child ? .5f : BuildingAnchor(item),flipped);
                g.DrawImageMirror(content.Picture(frame.Id),screen,frame.Source,flipped);
            }
            return;
        }
        if (!roadLayer && ManorCatalog.Default.FindItem(structure)?.Type == 4) return;
        // The snapshot positions the finished bridge at its exact depth and anchor.
        if (structure == FarmGame.FirstBridgeId && scene.HasOriginalBridge) return;
        if (structure == FarmGame.WhiteWhaleId) DrawWhaleBaby(g,bed,foot);
        else if (content.Catalog.Structure(structure, Game.GetUpgradeLevel(bed.Tile)) is {} building)
        {
            var item = ManorCatalog.Default.FindItem(structure);
            if (item?.IsResidentFood == true && crowd.HidesYaliFood(bed.Tile)) return;
            if (!draft && IsTumbler(structure)) DrawTumblerShadow(g, foot);
            bool mirrored = draft ? placementFlipped : Game.IsFlipped(bed.Tile);
            bool highlighted = IsLumberContributorHighlighted(bed.Tile);
            if (highlighted)
            {
                // Object.showAffectedEffect colors each affected object while inspecting the mill.
                g.PushState();
                g.ColorizeImages = true;
                g.Color = new Color(0, 128, 0);
            }
            int grade = Game.GetUpgradeLevel(bed.Tile);
            DrawPlacedStructure(g, item, building, foot, mirrored, grade, bed.Tile, draft);
            if (structure == 6008 && Game.FishingTrophyDegree is > 0 and var degree && content.Catalog.Variant(structure, degree) is {} trophy)
            {
                // Object.addFishAchievement adds the highest earned trophy to the iPad lake sprite.
                var body = StructureBounds(building, foot, BuildingAnchor(item), mirrored);
                int centerX = body.X + (mirrored ? 30 : 258), centerY = body.Y + body.Height - 133;
                var badge = new Rect((int)MathF.Round(centerX - trophy.Source.Width * .5f), (int)MathF.Round(centerY - trophy.Source.Height * .5f),
                    trophy.Source.Width, trophy.Source.Height);
                g.DrawImageMirror(content.Picture(trophy.Id), badge, trophy.Source, mirrored);
            }
            if (!draft && FarmGame.IsBlowingDecoration(structure))
                crowd.DrawBlowingParticles(g, content, bed.Tile, StructureBounds(building, foot, BuildingAnchor(item), mirrored));
            if (highlighted) g.PopState();
            if (item?.IsResidentFood == true || FarmGame.IsResidentToy(structure) || FarmGame.IsResidentDecoration(structure))
                crowd.DrawYaliFoodClock(g, bed.Tile, foot - new Vector2(0, building.Source.Height));
            if (!draft && grade > 0 && item is { Type: 5 })
            {
                houseSmoke ??= new(Render, content.Picture("Scenery_house_smoke"));
                houseSmoke.Draw(g, bed.Tile, item.Id, grade, mirrored,
                    StructureBounds(building, foot, BuildingAnchor(item), mirrored), animationTime);
            }
        }
        else DrawAtFoot(g, "Manor_sprites_soil", foot, scale);
        if (PreviousBatchPlant(bed.Tile) is {} previous)
        {
            if (previous > 0) DrawAtFoot(g, content.Catalog.Stage(previous, "mature") ??
                content.Catalog.World(previous) ?? content.Catalog.Seed, foot, scale);
            return;
        }
        CropStage stage = Game.GetPlot(bed.Tile, now);
        if (stage == CropStage.Empty) return;
        int plant = Game.GetPlantId(bed.Tile);
        // While the worker is on the way, the retail farm previews the full plant at opacity 100.
        if (stage == CropStage.Planted && Game.FieldWorkers.ContainsKey(bed.Tile))
        {
            int previewId = flowerPictures.TryGetValue(bed.Tile, out var picture) ? picture.DisplayId : plant;
            var preview = content.Catalog.Stage(previewId, "mature") ?? content.Catalog.World(previewId) ?? content.Catalog.Seed;
            g.PushState();
            g.ColorizeImages = true;
            g.Color = new Color(255,255,255,100);
            DrawAtFoot(g, preview, foot, scale);
            g.PopState();
            return;
        }
        string image = stage switch
        {
            CropStage.Planted => "sprout", CropStage.Watered => "watered",
            CropStage.Mature => "mature", CropStage.Withered => "withered",
            _ => throw new InvalidOperationException("Unknown crop stage.")
        };
        if (ManorCatalog.Default.FindItem(plant) is { Type: 26 })
        {
            var flower = Game.GetFlowerFrame(bed.Tile, now);
            plant = flower.Id;
            if (flower.Phase == 3 && flowerPictures.TryGetValue(bed.Tile, out var picture)) plant = picture.DisplayId;
            image = flower.Phase switch { 0 => "seed", 1 => "sprout", 2 => "watered", 3 => "growing", 4 => "mature", _ => "withered" };
        }
        ArtRegion crop = content.Catalog.Stage(plant, image) ??
            (stage == CropStage.Mature ? content.Catalog.World(plant) : null) ?? content.Catalog.Seed;
        if (stage is CropStage.Planted or CropStage.Watered && ManorCatalog.Default.FindItem(plant) is { Type: 3 or 30 })
        {
            string? phase = Game.GetCropPhase(bed.Tile, now) switch { 1 => "sprout", 2 => "watered", 3 => "growing", _ => null };
            crop = phase == null ? content.Catalog.Seed : content.Catalog.Stage(plant, phase) ?? content.Catalog.Seed;
        }
        DrawAtFoot(g, crop, foot, scale);
    }

    private void DrawPlacedStructure(DrawingContext g, CatalogItem? item, ArtRegion art, Vector2 foot, bool mirrored,int grade,Tile tile, bool preview = false)
    {
        if (item != null && IsTumbler(item.Id) && DrawTouchedTumbler(g, art, foot, mirrored, tile)) return;
        if (item != null && FarmGame.IsResidentCopter(item.Id) && crowd.DrawCopterFlight(g, content, tile, item.Id, foot, mirrored)) return;
        if (item?.Id == FarmGame.DandelionId && Game.GetStructureId(tile) == item.Id &&
            !crowd.HasResidentCall(tile) && !Game.IsProductionReady(tile, CurrentTime))
            art = content.Catalog.FirstVariant(item.Id) ?? art;
        if (item?.Id == OpenAirCinemaId && content.Catalog.World(OpenAirCinemaId) is {} cinemaBase) art = cinemaBase;
        float anchor = BuildingAnchor(item);
        Rect screen = StructureBounds(art,foot,anchor,mirrored);
        if (item != null)
        {
            if (Scenery.ManorScenery.IsLadybug(item.Id))
            {
                g.DrawImageMirror(content.Picture(art.Id), screen, art.Source, mirrored);
                scenery.DrawPlacedLadybug(g, item.Id, mirrored, tile, screen, animationTime, preview);
                return;
            }
            if (item.Id == FarmGame.WaterTowerId) { DrawWaterTowerBody(g, screen, mirrored); return; }
            if (item.Id == FarmGame.VacationSpringId)
            {
                g.DrawImageMirror(content.Picture(art.Id), screen, art.Source, mirrored);
                if (!preview) scenery.DrawSpringSteam(g, tile, screen, mirrored, animationTime);
                int frame = crowd.SpringCurtainFrame(tile);
                Rect source = new(frame % 4 * 100, frame / 4 * 100, 100, 100);
                int centerX = screen.X + (mirrored ? 60 : 266);
                int centerY = screen.Y + screen.Height - 120;
                g.DrawImageMirror(content.Picture("Scenery_spring_curtain"), new Rect(centerX - 50, centerY - 50, 100, 100), source, mirrored);
                return;
            }
            if (NightScene && night!.Object(g,item.Id,grade,screen,mirrored,anchor,tile.Y*Game.Map.Width+tile.X)) return;
            if (item.Id == OpenAirCinemaId)
            {
                g.DrawImageMirror(content.Picture(art.Id),screen,art.Source,mirrored);
                DrawOpenAirCinema(g,screen,mirrored);
                return;
            }
            if (!editing && scenery.TryDrawPlacedInteraction(g, item, art, screen, tile, mirrored, animationTime)) return;
            bool workerAnimation = item.BuildSeconds > 0 && item.Field("rest_place") is 3 or 4 && FarmGame.UsesBuildingWorker(item.Id);
            double started = workerAnimation || scenery.HasPlacedInteraction(item.Id)
                ? buildingAnimationStarts.GetValueOrDefault(tile, manorAnimationStart) : 0;
            if (!editing) started = scenery.PlacedIdleStart(tile, item.Id, animationTime, started);
            double elapsed = animationTime - started;
            if (workerAnimation && item.Field("rest_place") == 4 &&
                scenery.TryDrawBuildingActor(g, item.Id, foot, mirrored, elapsed, out _)) return;
            if (scenery.TryDrawPlaced(g, item, art, screen, mirrored, elapsed, item.Id == 14512 ? night : null, preview ? null : tile))
                return;
        }
        g.DrawImageMirror(content.Picture(art.Id),screen,art.Source,mirrored);
    }

    private void OnYaliFoodEaten(Vector2 foot, int experience)
    {
        if (experience > 0) farmAmounts.Add((foot - new Vector2(18, scene.TileHeight * .5f), experience, "FieldXp", animationTime));
    }

    private void DrawAtFoot(DrawingContext g, ArtRegion region, Vector2 foot, float scale, bool mirrored = false)
    {
        int w = (int)MathF.Round(region.Source.Width * scale), h = (int)MathF.Round(region.Source.Height * scale);
        g.DrawImageMirror(content.Picture(region.Id),
            new Rect((int)MathF.Round(foot.X - w * .5f), (int)MathF.Round(foot.Y - h), w, h), region.Source, mirrored);
    }

    private static float BuildingAnchor(CatalogItem? item) =>
        item is { SizeX: > 0, SizeY: > 0 } ? (float)item.SizeX / (item.SizeX + item.SizeY) : .5f;

    private (Vector2 Base, int ParentHeight) DrawBuildingPreview(DrawingContext g, CatalogItem item, ArtRegion art,
        Vector2 foot, bool mirrored)
    {
        if (item.Field("rest_place") == 4 &&
            scenery.TryDrawBuildingActor(g, item.Id, foot, mirrored, 0, out int moduleHeight))
            return (foot - new Vector2(0, moduleHeight), 0);

        var bounds = StructureBounds(art, foot, BuildingAnchor(item), mirrored);
        g.DrawImageMirror(content.Picture(art.Id), bounds, art.Source, mirrored);
        if (Scenery.ManorScenery.IsLadybug(item.Id))
            Scenery.ManorScenery.DrawLadybugWing(g, content, item.Id, 1, new(bounds.X + bounds.Width * .5f, bounds.Y + bounds.Height * .5f), mirrored, 0);
        return (new(bounds.X + .5f * bounds.Width, foot.Y - .5f * bounds.Height), bounds.Height);
    }

    private static Rect StructureBounds(ArtRegion art,Vector2 foot,float anchor,bool mirrored)
    {
        int w = art.Source.Width, h = art.Source.Height;
        return new((int)MathF.Round(foot.X - w * (mirrored ? 1 - anchor : anchor)),(int)MathF.Round(foot.Y - h),w,h);
    }

    private Rect ProductionFlagBounds(BedView bed)
    {
        int id = Game.GetStructureId(bed.Tile);
        if (id is FarmGame.LumberMillId or FarmGame.MineId or FarmGame.RanchId)
            return GameRoomFlagBounds(bed, MapPromptKind.Output);

        var item = ManorCatalog.Default.FindItem(id)!;
        var art = content.Catalog.Structure(id, Game.GetUpgradeLevel(bed.Tile));
        return DecorationOutputPromptBounds(bed, item, art, DecorationOutputPrompt(id));
    }

    internal Rect ProductionFlagAt(Tile site) => ProductionFlagBounds(VisibleSites().First(bed => bed.Tile == site));

    private Image DecorationOutputPrompt(int id) => content.Picture(
        FarmGame.UsesResidentFlag(id) ? "Scenery_resident_dispatch" : "HudExperience");

    private void DrawProductionFlag(DrawingContext g, BedView bed)
    {
        Rect badge = ProductionFlagBounds(bed);
        if (!badge.Intersects(WorldViewport)) return;
        int id = Game.GetStructureId(bed.Tile);
        string? symbol = id switch
        {
            FarmGame.LumberMillId => "LumberOutput", FarmGame.MineId => "MineOutput",
            FarmGame.RanchId => "RanchOutput", _ => null
        };
        if (symbol == null) g.DrawImage(DecorationOutputPrompt(id), badge.X, badge.Y, badge.Width, badge.Height);
        else DrawGameRoomFlag(g, badge, symbol);
    }

    private bool ShowsOutputFlag(Tile site, DateTimeOffset now) => Game.IsProductionReady(site, now) || Game.IsCopterWaiting(site);

    private Tile? PickProductionFlag(Vector2 screen)
    {
        var sites = VisibleSites();
        for (int i = sites.Length - 1; i >= 0; i--)
            if (tutorialPointer?.Site != sites[i].Tile && ShowsOutputFlag(sites[i].Tile, CurrentTime) &&
                ManorHud.Inside(ProductionFlagBounds(sites[i]), screen))
                return sites[i].Tile;
        return null;
    }

    private void DrawAtFoot(DrawingContext g, string id, Vector2 foot, float scale = 1)
    {
        Image image = content.Picture(id);
        int w = (int)MathF.Round(image.Width * scale), h = (int)MathF.Round(image.Height * scale);
        g.DrawImage(image, (int)MathF.Round(foot.X - w * .5f), (int)MathF.Round(foot.Y - h), w, h);
    }

    private void Outline(DrawingContext g, Tile t, Color color)
    {
        Vector2 s = ToScreen(t);
        int x = (int)s.X, y = (int)s.Y, w = scene.TileWidth / 2, h = scene.TileHeight / 2;
        g.Color = color;
        g.DrawLine(x - w, y, x, y - h); g.DrawLine(x, y - h, x + w, y);
        g.DrawLine(x + w, y, x, y + h); g.DrawLine(x, y + h, x - w, y);
    }
}
