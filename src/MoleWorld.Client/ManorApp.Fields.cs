using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private const int FieldLeft = 683, ListLeft = 699, ListTop = 100, RowHeight = 179;
    private static readonly Rect FieldClose = new(945, 10, 69, 69);
    private enum FieldDialog { None, Locked, SeedRequirement, BuySeed, BuyBatch, Remove, Accelerate }
    private enum SeedLock { None, RequiredObject, Level, Progress, Worker, Gold, Shells }
    private FieldDialog fieldDialog;
    private SeedLock fieldLock;
    private Tile fieldTile;
    private CatalogItem[] fieldSeeds = [];
    private int fieldSeedIndex, ordinaryFieldScroll, fieldPlant;
    private readonly ManorListScroll fieldList = new(new(ListLeft, ListTop, 325, Height - ListTop));
    private int flowerInfoRemaining;
    private DateTimeOffset nextFlowerInfoUpdate;
    private int seedBed, seedHouse, batchQuote;
    private Residents.ResidentMessageBox? batchConfirmation;
    private string fieldMessage = "";
    private Dictionary<int, Rect>? flowerMarkers;
    private readonly record struct CropFlag(double Started, int FlowerId = 0, bool UseFullIcon = false);
    private readonly Dictionary<Tile,CropFlag> cropFlags = [];
    internal (int Key, Tile Site, int PlantId, int Action, Vector2 Position)[] FieldResidents => crowd.FieldResidents;
    internal (int Key, Tile Site, int BedId, int Action, Vector2 Position)[] TillingResidents => crowd.TillingResidents;
    internal bool ChoosingSeed => page == Page.FieldSeeds;
    internal int FocusedFieldSeedId => ChoosingSeed && fieldSeeds.Length > 0 ? fieldSeeds[fieldSeedIndex].Id : 0;
    internal bool ReadingCrop => page == Page.FieldInfo;

    private Rect CropFlagBounds(BedView bed)
    {
        int kind = Game.GetStructureId(bed.Tile);
        int farmHeight = content.Catalog.Structure(kind, 0)?.Source.Height ?? 0;
        var flag = content.Picture("ProductionFlag");
        float scale = kind == 2001 ? 2 / 3f : 1;
        float offset = farmHeight * (kind == FarmGame.LandId ? .6f : kind == 2001 ? 1.2f : 1);
        if (!cropFlags.TryGetValue(bed.Tile, out var state)) cropFlags[bed.Tile] = state = new(animationTime);
        double phase = (animationTime - state.Started) % 3;
        offset += farmHeight * .4f * (float)(Math.Min(phase, 3 - phase) / 1.5);
        var foot = bed.Foot - camera;
        int width = (int)MathF.Round(flag.Width * scale), height = (int)MathF.Round(flag.Height * scale);
        return new((int)MathF.Round(foot.X - width * .5f), (int)MathF.Round(foot.Y - offset) - height, width, height);
    }

    internal Rect CropFlagAt(Tile tile) => CropFlagBounds(VisibleSites().First(bed => bed.Tile == tile));

    private Tile? PickCropFlag(Vector2 point)
    {
        var sites = VisibleSites();
        for (int i = sites.Length - 1; i >= 0; i--)
            if (tutorialPointer?.Site != sites[i].Tile && Game.GetPlot(sites[i].Tile, CurrentTime) == CropStage.Mature &&
                ManorHud.Inside(CropFlagBounds(sites[i]), point))
                return sites[i].Tile;
        return null;
    }

    private void ObserveFlowerFlag(Tile tile, int phase, int displayId)
    {
        if (phase != 4)
        {
            if (PreviousBatchPlant(tile) is not > 0) cropFlags.Remove(tile);
            return;
        }
        if (!cropFlags.TryGetValue(tile, out var flag)) flag = new(animationTime);
        if (flag.FlowerId == displayId) return;
        // AlarmFlag initially selects the full night icon. Subsequent palette changes use the small flower artwork.
        bool full = flag.FlowerId == 0 && displayId != Game.GetPlantId(tile);
        cropFlags[tile] = flag with { FlowerId = displayId, UseFullIcon = full };
    }

    private void DrawCropFlag(DrawingContext g, BedView bed, int? previousPlant = null)
    {
        Rect box = CropFlagBounds(bed);
        if (!box.Intersects(WorldViewport)) return;
        g.DrawImage(content.Picture("ProductionFlag"), box.X, box.Y, box.Width, box.Height);
        int id = previousPlant ?? Game.GetPlantId(bed.Tile);
        ArtRegion? marker = content.Catalog.Icon(id);
        if (ManorCatalog.Default.FindItem(id)?.Type == 26)
        {
            if (!previousPlant.HasValue)
            {
                var flower = Game.GetFlowerFrame(bed.Tile, CurrentTime);
                id = flower.Id;
                ObserveFlowerFlag(bed.Tile, flower.Phase, id);
            }
            if (flowerMarkers == null)
            {
                using var regions = JsonDocument.Parse(content.Data("FieldFlowerRegions"));
                flowerMarkers = regions.RootElement.EnumerateObject().ToDictionary(
                    entry => int.Parse(entry.Name, System.Globalization.CultureInfo.InvariantCulture),
                    entry => new Rect(entry.Value[0].GetInt32(), entry.Value[1].GetInt32(),
                        entry.Value[2].GetInt32(), entry.Value[3].GetInt32()));
            }
            marker = content.Catalog.Icon(id);
            bool full = cropFlags.TryGetValue(bed.Tile, out var flag) && flag.UseFullIcon && flag.FlowerId == id;
            if (!full && flowerMarkers.TryGetValue(id, out var region))
                marker = new ArtRegion("FieldFlowerMarks", region);
        }
        if (marker is not {} icon) return;
        float factor = Math.Min((float)box.Width / icon.Source.Width, box.Height * .5f / icon.Source.Height);
        int w = (int)MathF.Round(icon.Source.Width * factor), h = (int)MathF.Round(icon.Source.Height * factor);
        icon.Draw(g, content, new(box.X + (box.Width - w) / 2, box.Y + (int)MathF.Round(box.Height * .1f), w, h));
    }

    private string FieldString(string key) => content.Strings("FieldStrings")[key];

    private bool FieldInteraction(Tile tile, bool alarm = false)
    {
        int bed = Game.GetStructureId(tile);
        if (!FarmGame.IsSeedBed(bed)) return false;
        var land = Game.GetLand(tile);
        if (land == LandStage.Building)
        {
            PlayFarmSound(32);
            selected = null;
            return true;
        }
        if (land != LandStage.Ready) return false;
        fieldTile = tile;
        if (!alarm) selected = tile;
        fieldDialog = FieldDialog.None;
        CropStage stage = Game.GetPlot(tile, CurrentTime);
        if (!alarm && stage != CropStage.Withered) PlayFarmSound(32);
        switch (stage)
        {
            case CropStage.Empty:
                OpenFieldSeeds(bed);
                break;
            case CropStage.Mature:
            case CropStage.Withered:
                Game.FinishField(tile, CurrentTime);
                cropFlags.Remove(tile);
                if (!alarm) selected = null;
                SaveProgress();
                break;
            default:
                fieldPlant = Game.GetPlantId(tile);
                nextFlowerInfoUpdate = DateTimeOffset.MinValue;
                page = Page.FieldInfo;
                break;
        }
        return true;
    }

    private void OpenFieldSeeds(int bed, int house = 0)
    {
        seedBed = bed;
        seedHouse = house;
        batchQuote = 0;
        batchConfirmation = null;
        fieldDialog = FieldDialog.None;
        var seeds = ManorCatalog.Default.Items.Where(i => FarmGame.SeedFitsBed(bed, i));
        if (bed == FarmGame.LandId)
        {
            // GameData.load:type: uses priority, then level, cost and object ID for ordinary crops.
            fieldSeeds = seeds.OrderBy(i => i.Field("priority") == 0)
                .ThenBy(i => i.Field("priority"))
                .ThenBy(i => i.Field("priority") == 0 ? i.Level : 0)
                .ThenBy(i => i.Field("priority") == 0 ? i.CostGold : 0)
                .ThenBy(i => i.Id).ToArray();
        }
        else fieldSeeds = seeds.Where(i => i.HasPrice && !i.Fields.ContainsKey("invalid"))
            .OrderBy(i => i.Level).ThenBy(i => i.Id).ToArray();
        fieldList.SetContentLength(fieldSeeds.Length * RowHeight);
        fieldList.SetRows(fieldSeeds.Length, RowHeight, i => fieldSeeds[i].Name, i =>
        {
            fieldSeedIndex = i;
            ChooseFieldSeed();
        });
        fieldList.ScrollTo(bed == FarmGame.LandId && house == 0 ? ordinaryFieldScroll : 0);
        fieldSeedIndex = (int)fieldList.Offset / RowHeight;
        page = Page.FieldSeeds;
    }

    private SeedLock GetSeedLock(CatalogItem seed)
    {
        if (seed.Field("req_id") is > 0 and var req && Game.OwnedCount(req) == 0) return SeedLock.RequiredObject;
        if (seed.OfflineLevel > Game.Level) return SeedLock.Level;
        if (!Game.CanSelectPlant(seed.Id)) return SeedLock.Progress;
        if (seed.Field("need_farmer_to_build") > Game.AvailableResidentCount) return SeedLock.Worker;
        if (seed.CostGold > Game.Coins) return SeedLock.Gold;
        if (seed.CostVipGold > Game.BonusCurrency) return SeedLock.Shells;
        return SeedLock.None;
    }

    private static string SeedRequiredName(CatalogItem seed) =>
        ManorCatalog.Default.FindItem(seed.Field("req_id"))?.Name ?? "";

    private string SeedLockText(CatalogItem seed, SeedLock reason) => reason switch
    {
        SeedLock.RequiredObject => FieldString("REQUIRES_ANOTHER_OBJECT").Replace("%@", SeedRequiredName(seed)),
        SeedLock.Level => FieldString("REQUIRES_LEVEL").Replace("%d", seed.OfflineLevel.ToString()),
        SeedLock.Progress => "需要完成相应任务",
        SeedLock.Worker => FieldString("NO_IDLE_FARMER"),
        SeedLock.Gold => FieldString("NO_GOLD_TITLE"),
        SeedLock.Shells => FieldString("NO_VIPGOLD_TITLE"),
        _ => ""
    };

    private void ChooseFieldSeed()
    {
        if (fieldSeeds.Length == 0) return;
        CatalogItem seed = fieldSeeds[fieldSeedIndex];
        fieldLock = GetSeedLock(seed);
        if (fieldLock != SeedLock.None)
        {
            bool offer = seedBed == FarmGame.LandId && seedHouse == 0 &&
                fieldLock is SeedLock.RequiredObject or SeedLock.Worker or SeedLock.Gold;
            fieldDialog = offer ? FieldDialog.SeedRequirement : FieldDialog.Locked;
            fieldMessage = fieldLock switch
            {
                SeedLock.Level => FieldString("REQUIRES_LEVEL_CROP").Replace("%d", seed.OfflineLevel.ToString()),
                SeedLock.RequiredObject when offer => "需要%@来解锁此物品哦！现在就去购买%@吗？".Replace("%@", SeedRequiredName(seed)),
                SeedLock.Worker when offer => "暂时没有空闲摩尔哦！需要用超级贝壳招募额外的摩尔吗？",
                SeedLock.Gold when offer => "摩尔豆不足哦！需要现在去用超级贝壳兑换一些摩尔豆吗？",
                _ => SeedLockText(seed, fieldLock)
            };
            return;
        }
        PlayFarmSound(36);
        if (seedHouse != 0)
        {
            int count = Game.GetCropHouseStock(seedHouse, seed.Id, CurrentTime).CanSow;
            if (seed.Type is 26 or 30 && seed.CostVipGold > 0)
            {
                if (count == 0) return;
                PlayFarmSound(60);
                batchQuote = count;
                batchConfirmation = Residents.ResidentMessageBox.Confirm(FieldString("FLOWER_SEED_USING_VIPGOLD")
                    .Replace("%d", (count * seed.CostVipGold).ToString()).Replace("%@", seed.Name));
                fieldDialog = FieldDialog.BuyBatch;
            }
            else SowFromHouse(seed.Id, count, false);
            return;
        }
        if (seed.Type is 26 or 30 && seed.CostVipGold > 0)
        {
            PlayFarmSound(60);
            fieldDialog = FieldDialog.BuySeed;
            fieldMessage = FieldString("FLOWER_SEED_USING_VIPGOLD").Replace("%d", seed.CostVipGold.ToString()).Replace("%@", seed.Name);
            return;
        }
        SowSelectedField(seed.Id);
    }

    private void SowSelectedField(int plantId)
    {
        confirmedSowSoundPlayed = fieldDialog == FieldDialog.BuySeed;
        try
        {
            if (!Game.SowField(fieldTile, plantId, CurrentTime, crowd.SelectFieldWorker(Game, fieldTile))) return;
        }
        finally { confirmedSowSoundPlayed = false; }
        crowd.BindFieldWorker(Game, fieldTile);
        ShowPurchaseCost(fieldTile, plantId, animationTime);
        CloseFieldSeeds();
        SaveProgress();
    }

    private Vector2 PropertyRewardOrigin(Tile tile)
    {
        var property = ManorCatalog.Default.FindItem(Game.GetStructureId(tile))!;
        return scene.BedFoot(tile) - new Vector2(18, property.SizeY * scene.TileHeight * .5f);
    }

    private void ShowPurchaseCost(Tile tile, int itemId, double start)
    {
        var item = ManorCatalog.Default.FindItem(itemId)!;
        var origin = PropertyRewardOrigin(tile) - new Vector2(0, 1.2f * IpadUi.FontHeight);
        if (item.CostGold > 0) farmAmounts.Add((origin,-item.CostGold,"FieldGold",start));
        if (item.CostVipGold > 0) farmAmounts.Add((origin,-item.CostVipGold,"FieldShell",start));
    }

    private void OnPropertyPurchased(Tile tile, int itemId) => ShowPurchaseCost(tile, itemId, animationTime);

    private double HarvestAnimationStart(Tile tile, int produceId) =>
        batchEstate == Game && batchBeds.TryGetValue(tile, out var change) && change.PreviousPlant == produceId
            ? Math.Max(animationTime, change.Until) : animationTime;

    private void OnCropHarvested(Tile tile, int produceId, int gold, int experience)
    {
        var origin = PropertyRewardOrigin(tile);
        var itemRow = origin - new Vector2(0, 1.2f * IpadUi.FontHeight);
        double start = HarvestAnimationStart(tile, produceId);
        bool fruit = Game.GetStructureId(tile) == FarmGame.NurseryId;
        if (fruit) farmAmounts.Add((itemRow, 3, "HudFruit", start));
        if (gold > 0)
        {
            // GoldSprite moves nursery amounts of four or more down to clear the three-fruit row.
            var goldRow = fruit && gold >= 4 ? itemRow + new Vector2(0, 2.2f * IpadUi.FontHeight) : itemRow;
            farmAmounts.Add((goldRow, gold, "FieldGold", start));
        }
        if (experience > 0) farmAmounts.Add((origin, experience, "FieldXp", start));
    }

    private void OnFlowerHarvested(Tile tile, int flowerId, int experience)
    {
        double start = HarvestAnimationStart(tile, flowerId);
        var origin = PropertyRewardOrigin(tile);
        farmAmounts.Add((origin - new Vector2(0, 1.2f * IpadUi.FontHeight), 1, "FieldFlower", start));
        if (experience > 0) farmAmounts.Add((origin, experience, "FieldXp", start));
    }

    private void OnSeedBedCompleted(Tile tile, int experience, int gold)
    {
        var origin = PropertyRewardOrigin(tile);
        if (experience > 0) farmAmounts.Add((origin,experience,"FieldXp",animationTime));
        if (gold > 0) farmAmounts.Add((origin - new Vector2(0, 1.2f * IpadUi.FontHeight),gold,"FieldGold",animationTime));
    }

    private string CropDuration(int seconds, bool ordinary) => ordinary
        ? seconds >= 3600 ? content.Format($"{seconds / 3600}小时") : seconds >= 60 ? content.Format($"{seconds / 60}分钟") : content.Format($"{seconds}秒")
        : seconds >= 3600 ? content.Format($"{seconds / 3600}小时{seconds % 3600 / 60}分") :
            seconds >= 60 ? content.Format($"{seconds / 60}分{seconds % 60}秒") : content.Format($"{seconds}秒");

    private void DrawField(DrawingContext g)
    {
        DrawScene(g, showFarmAmounts: true);
        g.SetColorizeImages(false);
        BeginManorSidePane(g, 697);
        g.DrawImage(content.Picture("FieldEdge"), FieldLeft, 0);
        if (ChoosingSeed) DrawFieldSeeds(g); else DrawGrowingInfo(g);
        g.DrawImage(content.Picture("FieldClose"), FieldClose.X, FieldClose.Y);
        g.PopState();
        if (fieldDialog == FieldDialog.None) return;
        if (fieldDialog == FieldDialog.BuyBatch) { batchConfirmation!.Draw(g, hud, content); return; }
        ManorHud.ShadeViewport(g, new(0, 0, 0, 115));
        g.DrawImage(content.Picture("TravelMessage"), 309, 240);
        hud.Wrap(g, fieldMessage, new(375, 286, 290, 120), 22, ManorHud.Cream);
        if (fieldDialog == FieldDialog.Locked) g.DrawImage(content.Picture("TravelConfirm"), 459, 438);
        else
        {
            g.DrawImage(content.Picture("TravelConfirm"), 386, 438);
            g.DrawImage(content.Picture("TravelCancel"), 551, 438);
        }
    }

    private void FieldArt(DrawingContext g, string id, int x, int y)
    {
        var image = content.Picture("Field" + id);
        g.DrawImage(image, x - image.Width / 2, y - image.Height / 2);
    }

    private void DrawInfoProgress(DrawingContext g, int percent, int seconds) =>
        DrawInfoProgress(g, hud, content, percent, seconds, FieldString("TIME_LEFT"));

    internal static void DrawInfoProgress(DrawingContext g, ManorHud hud, ManorContent content, int percent, int seconds, string timeFormat)
    {
        g.DrawImage(content.Picture("FieldBar"), 727, 391);
        var bar = content.Picture("FieldProgress");
        int pixels = bar.Width * percent / 100;
        if (pixels > 0) g.DrawImage(bar, new Rect(727,391,pixels,bar.Height), new Rect(0,0,pixels,bar.Height));
        hud.Text(g, percent+"%", 965, 400-hud.LineHeight(IpadUi.UiFontSize)/2, IpadUi.UiFontSize, new Color(102,0,0));
        g.DrawImage(content.Picture("FieldTimer"), 727, 440);
        string remaining = FormatRemainingTime(seconds, timeFormat);
        hud.Text(g, remaining, 854-hud.TextWidth(remaining,20)/2, 452-hud.LineHeight(20)/2, 20, new Color(255,255,204));
    }

    internal static string FormatRemainingTime(int seconds, string timeFormat)
    {
        var parts = timeFormat.Split("%d", StringSplitOptions.None);
        if (parts.Length != 4) throw new InvalidDataException("TIME_LEFT requires hours, minutes and seconds.");
        return $"{parts[0]}{seconds / 3600}{parts[1]}{seconds / 60 % 60}{parts[2]}{seconds % 60}{parts[3]}";
    }

    private void FieldLabel(DrawingContext g, string text, int x, int y, Color color, bool center = true, int size = IpadUi.UiFontSize)
    {
        hud.Text(g, text, x - (center ? hud.TextWidth(text, size) / 2 : 0), y - hud.LineHeight(size) / 2, size, color);
    }

    private void FieldIcon(DrawingContext g, int id, int x, int y, int maxSize)
    {
        if (content.Catalog.Icon(id) is not {} region) return;
        float scale = Math.Min(1, maxSize / (float)Math.Max(region.Source.Width, region.Source.Height));
        int w = (int)MathF.Round(region.Source.Width * scale), h = (int)MathF.Round(region.Source.Height * scale);
        region.Draw(g, content, new(x - w / 2, y - h / 2, w, h));
    }

    private void DrawFieldSeeds(DrawingContext g)
    {
        fieldList.Draw(g, DrawFieldSeedRows);
        g.DrawImage(content.Picture("FieldHeader"), 697, 0);
        FieldArt(g, seedBed switch { 2001 => "Flowers", FarmGame.NurseryId => "Fruit", _ => "Crops" }, 841, 41);
    }

    private void DrawFieldSeedRows(DrawingContext g)
    {
        float offset = fieldList.Offset;
        for (int i = (int)(offset / RowHeight); i < fieldSeeds.Length; i++)
        {
            int bottom = ListTop + (i + 1) * RowHeight;
            if (bottom - RowHeight - offset >= Height) break;
            CatalogItem seed = fieldSeeds[i];
            FieldArt(g, "Item", ListLeft + 103, bottom - 90);
            bool fruit = seed.Type == 30;
            bool ordinary = seed.Type == 3;
            if (fruit) g.DrawImage(content.Picture("FieldStats"), ListLeft + 189, bottom - 162, 113, 143);
            else FieldArt(g, "Stats", ListLeft + 245, bottom - 90);
            int displayedPlant = Game.DisplayPlantId(seed, CurrentTime);
            FieldIcon(g, displayedPlant, ListLeft + 103, bottom - 82, 130);
            FieldLabel(g, seed.Name, ListLeft + 102, bottom - 155, new Color(102, 0, 0));
            bool shells = seed.CostVipGold > 0;
            int costY = bottom - (fruit ? 147 : 127), durationY = bottom - (fruit ? 122 : 102);
            int outputY = bottom - (fruit ? 67 : 77), xpY = bottom - (fruit ? 37 : 52);
            FieldArt(g, shells ? "Shell" : "Gold", ListLeft + 215, costY);
            FieldArt(g, seed.Type == 26 ? "Flower" : "Gold", ListLeft + 215, outputY);
            FieldArt(g, "Xp", ListLeft + 215, xpY);
            Color ink = new(255, 255, 204);
            int numberSize = ordinary ? 16 : IpadUi.UiFontSize;
            FieldLabel(g, (shells ? seed.CostVipGold : seed.CostGold).ToString(), ListLeft + 240, costY, ink, false, numberSize);
            FieldLabel(g, CropDuration(seed.BuildSeconds, ordinary), ListLeft + 245, durationY, ink,
                size: ordinary ? 17 : IpadUi.UiFontSize);
            if (fruit)
            {
                var produce = content.Picture("HudFruit");
                g.DrawImage(produce, ListLeft + 215 - produce.Width / 2, bottom - 97 - produce.Height / 2);
                FieldLabel(g, "3", ListLeft + 240, bottom - 97, ink, false);
            }
            int yield = seed.Type == 26 ? 1 : seed.RewardGold;
            FieldLabel(g, yield.ToString(), ListLeft + 240, outputY, ink, false, numberSize);
            int experience = seed.RewardExperience * (displayedPlant == seed.Id ? 1 : 2);
            FieldLabel(g, experience.ToString(), ListLeft + 240, xpY, ink, false, numberSize);
            string locked = SeedLockText(seed, GetSeedLock(seed));
            if (locked.Length > 0)
            {
                FieldArt(g, "Locked", ListLeft + 103, bottom - 90);
                FieldLabel(g, locked, ListLeft + 103, bottom - 90, new Color(153, 51, 0),
                    size: ordinary ? IpadUi.UiFontSize - 2 : IpadUi.UiFontSize);
            }
        }
    }

    private int FieldCost(CatalogItem seed)
    {
        int reduction = seed.Field("accelerate_seconds_per_super_potato");
        return reduction < 1 ? 0 : (Game.SecondsUntilMature(fieldTile, CurrentTime) + reduction - 1) / reduction;
    }

    private void DrawGrowingInfo(DrawingContext g)
    {
        if (ManorCatalog.Default.FindItem(fieldPlant) is not {} seed) return;
        int remaining;
        if (seed.Type == 26)
        {
            // CropInfoView keeps the original seed icon and polls its progress every half second.
            var now = CurrentTime;
            if (now >= nextFlowerInfoUpdate)
            {
                flowerInfoRemaining = Game.SecondsUntilMature(fieldTile, now);
                nextFlowerInfoUpdate = now.AddMilliseconds(500);
            }
            remaining = flowerInfoRemaining;
        }
        else remaining = Game.SecondsUntilMature(fieldTile, CurrentTime);
        int percent = seed.BuildSeconds > 0 ? Math.Clamp((seed.BuildSeconds - remaining) * 100 / seed.BuildSeconds, 0, 100) : 100;
        g.DrawImage(content.Picture("FieldInfo"), 721, 50);
        FieldLabel(g, seed.Name, 854, 66, ManorHud.Cream);
        if (seed.Type == 26) FieldIcon(g, seed.Id, 854, 234, int.MaxValue);
        else FieldIcon(g, seed.Id, 854, 221, 265);
        if (seed.Field("destroyable") != 0) FieldArt(g, "Delete", 727, 354);
        g.DrawImage(content.Picture("FieldBar"), 727, 391);
        var bar = content.Picture("FieldProgress");
        int pixels = bar.Width * percent / 100;
        if (pixels > 0) g.DrawImage(bar, new Rect(727, 391, pixels, bar.Height), new Rect(0, 0, pixels, bar.Height));
        FieldLabel(g, $"{percent}%", 965, 400, new Color(102, 0, 0), false);
        g.DrawImage(content.Picture("FieldTimer"), 727, 440);
        FieldLabel(g, content.Format($"剩余{remaining / 3600}小时{remaining % 3600 / 60}分{remaining % 60}秒"), 854, 452, ManorHud.Cream);
        FieldArt(g, "Note", 854, 543);
        hud.Wrap(g, FieldString("VIPGOLD_QUICK_WORK"), new(730, 514, 248, 75), 22, ManorHud.Cream);
        FieldArt(g, "Quick", 776, 679);
        FieldLabel(g, FieldCost(seed).ToString(), 755, 696, new Color(255, 0, 0));
    }

    private void ConfirmField(bool yes)
    {
        if (fieldDialog == FieldDialog.BuyBatch)
        {
            int maximum = batchQuote;
            batchQuote = 0;
            batchConfirmation = null;
            fieldDialog = FieldDialog.None;
            if (yes) SowFromHouse(fieldSeeds[fieldSeedIndex].Id, maximum, true);
            return;
        }
        if (yes && fieldDialog == FieldDialog.SeedRequirement)
        {
            CloseFieldSeeds();
            if (fieldLock == SeedLock.Gold) OpenBeanExchange();
            else
            {
                int item = fieldLock == SeedLock.Worker ? 19001 : fieldSeeds[fieldSeedIndex].Field("req_id");
                if (store.OpenQuestItem(Game, item)) page = Page.Shop;
            }
        }
        if (yes && fieldDialog == FieldDialog.BuySeed) SowSelectedField(fieldSeeds[fieldSeedIndex].Id);
        if (yes && fieldDialog is FieldDialog.Remove or FieldDialog.Accelerate)
        {
            if (fieldDialog == FieldDialog.Remove) Game.RemoveGrowingCrop(fieldTile, fieldPlant, CurrentTime);
            else if (Game.GetPlantId(fieldTile) == fieldPlant) Game.Accelerate(fieldTile, CurrentTime);
            page = Page.Manor;
            SaveProgress();
        }
        fieldDialog = FieldDialog.None;
    }

    private void ActOnGrowingCrop(bool remove)
    {
        if (ManorCatalog.Default.FindItem(fieldPlant) is not {} seed || Game.GetPlantId(fieldTile) != seed.Id) { page = Page.Manor; return; }
        if (remove && seed.Field("destroyable") != 0)
        {
            fieldDialog = FieldDialog.Remove;
            fieldMessage = FieldString(seed.Type == 26 ? "REMOVE_FLOWER_CONTENT" : "REMOVE_CROP_CONTENT").Replace("%@", seed.Name);
        }
        else if (!remove && FieldCost(seed) is > 0 and var cost)
        {
            fieldDialog = Game.BonusCurrency >= cost ? FieldDialog.Accelerate : FieldDialog.Locked;
            fieldMessage = fieldDialog == FieldDialog.Locked ? FieldString("NO_VIPGOLD_TITLE") :
                FieldString("USE_VIPGOLD_CONTENT").Replace("%d", cost.ToString());
        }
    }

    private void CloseFieldSeeds()
    {
        // CropViewLayer detaches without cleanup and keeps the table position for the next field.
        if (seedBed == FarmGame.LandId && seedHouse == 0)
        {
            ordinaryFieldScroll = (int)fieldList.Offset;
            selected = null;
        }
        page = Page.Manor;
    }

    private void FieldKey(KeyCode key)
    {
        if (fieldDialog == FieldDialog.BuyBatch)
        {
            if (batchConfirmation!.Key(key) is bool answer) ConfirmField(answer);
            return;
        }
        if (fieldDialog != FieldDialog.None)
        {
            if (key is KeyCode.Escape or KeyCode.Back) ConfirmField(false);
            if (key is KeyCode.Space or KeyCode.Return) ConfirmField(true);
            return;
        }
        if (key is KeyCode.Escape or KeyCode.Back)
        {
            if (ChoosingSeed) CloseFieldSeeds();
            else page = Page.Manor;
            return;
        }
        if (!ChoosingSeed || fieldSeeds.Length == 0) return;
        if (key is KeyCode.Up or KeyCode.Down)
        {
            fieldSeedIndex = Math.Clamp(fieldSeedIndex + (key == KeyCode.Up ? -1 : 1), 0, fieldSeeds.Length - 1);
            fieldList.ScrollTo(fieldSeedIndex * RowHeight);
        }
        if (key is KeyCode.Space or KeyCode.Return) ChooseFieldSeed();
    }
}
