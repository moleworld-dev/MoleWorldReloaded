using System.Numerics;

namespace MoleWorld.Client.Regions;

internal readonly record struct IslandEditTarget(int Id, IslandTile Site);
internal sealed record IslandPlacement(IslandTile Site, bool Flipped);

internal sealed partial class IslandSave
{
    public int EditVersion { get; set; }
    public Dictionary<int, IslandPlacement> FacilityEdits { get; set; } = [];
    public List<IslandTile> FlippedCacti { get; set; } = [];
    public Dictionary<int, int> IslandGoods { get; set; } = [];
}

internal sealed partial class GoldenIslandGame
{
    private bool pendingSouvenir;
    internal int PendingPlacementId => Planting ? 32020 : PendingBuild?.Id ?? PendingDecor?.Id ?? 0;

    // NewSceneVillageMenuLayer.canBuyMultiple: checks the remaining balance after each purchase.
    internal bool CanBuyAnother(int id) => decorTypes.TryGetValue(id, out var item) && item.Store && !item.IsAnimal &&
        State.Coins >= item.Coins && (id is >= 17101 and <= 17104 ||
            item.BuildSeconds == 0 && !item.NeedsWorker && item.Limit == 0 && item.Shells <= 0);

    internal bool CanPlacePending(IslandTile site, bool flip) => PendingPlacementId != 0 &&
        (!Planting || !Buildings.Any(b => b.Approach.Select(IslandTile.Read).Contains(site))) &&
        CanPutEdit(PendingPlacementId, site, flip, null);

    internal bool ConfirmPlacement(IslandTile site, bool flip)
    {
        if (!CanPlacePending(site, flip))
        {
            Status = PendingDecor?.Kind == 36 ? "请选择已开放水域内完整的空位。" : "请留出门口和通道，换一块空地。";
            return false;
        }
        bool placed = Planting ? ConfirmCactus(site, flip) :
            PendingBuild is {} plan ? ConfirmShop(plan, site, flip) :
            PendingDecor is {} decor && ConfirmDecor(decor, site, flip);
        if (!placed) return false;
        ApplyIslandEdit();
        return true;
    }

    internal bool HasIslandWarehouse => State.Decor.Any(d => d.Id == 32021);
    internal IReadOnlyDictionary<int, int> WarehouseStock => State.IslandGoods;
    internal IslandTile CurrentCafeSite => State.FacilityEdits.TryGetValue(32031, out var edit) ? edit.Site : CafeSite;

    private IslandTile FacilitySite(IslandObject obj) =>
        State.FacilityEdits.TryGetValue(obj.Id, out var edit) ? edit.Site : new(obj.X, obj.Y);

    private IEnumerable<(IslandEditTarget Target,bool Flipped)> EditObjects()
    {
        foreach (var obj in Map.Objects.Where(o => o.Id is 30001 or 30002))
            yield return (new(obj.Id, FacilitySite(obj)), State.FacilityEdits.GetValueOrDefault(obj.Id)?.Flipped == true);
        foreach (var shop in State.Shops) yield return (new(shop.Id, shop.Site), shop.Flipped);
        foreach (var decor in State.Decor)
            if (!IsIslandAnimal(decor.Id)) yield return (new(decor.Id, decor.Site), decor.Flipped);
        foreach (var site in State.Cacti) yield return (new(32020, site), State.FlippedCacti.Contains(site));
        if (State.Expansion >= 3) yield return (new(32031, CurrentCafeSite), State.FacilityEdits.GetValueOrDefault(32031)?.Flipped == true);
    }

    internal bool IsEditTarget(IslandEditTarget target) => !IsFinishingConstruction(target) && EditObjects().Any(o => o.Target == target);
    internal bool EditFlip(IslandEditTarget target)
    {
        if (target.Id is 30001 or 30002 or 32031) return State.FacilityEdits.GetValueOrDefault(target.Id)?.Flipped == true;
        if (target.Id == 32020) return State.FlippedCacti.Contains(target.Site);
        if (IsShopId(target.Id)) return FindEditShop(target)?.Flipped == true;
        return State.Decor.FirstOrDefault(d => d.Id == target.Id && d.Site == target.Site)?.Flipped == true;
    }

    private static bool IsShopId(int id) => id is >= 30101 and <= 30105;
    private IslandShop? FindEditShop(IslandEditTarget target) =>
        State.Shops.FirstOrDefault(shop => shop.Id == target.Id && shop.Site == target.Site);
    private int EditLayer(int id) => decorTypes.TryGetValue(id, out var d) ? d.Kind : 14;
    private bool BlocksWalkEdit(int id) => !decorTypes.TryGetValue(id, out var decor) || decor.BlocksWalking;
    private (int Width, int Height) EditSize(int id)
    {
        if (id == 30001) return (4,4);
        if (id == 30002) return (5,5);
        if (id == 32031) return (3,3);
        if (IsShopId(id)) { var b = Blueprint(id); return (b.Width, b.Height); }
        var d = Decor(id);
        return (d.Width, d.Height);
    }

    internal IEnumerable<IslandTile> EditCells(IslandEditTarget target, bool flip)
    {
        var (w, h) = EditSize(target.Id);
        return flip ? IslandCells(target.Site, h, w) : IslandCells(target.Site, w, h);
    }

    private static IEnumerable<IslandTile> IslandCells(IslandTile site, int width, int height)
    {
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                yield return new(site.X + x - y, site.Y - (x + y + (site.X & 1)) / 2);
    }

    private HashSet<IslandTile> BaseIslandLand()
    {
        var land = Map.Walkable.Select(IslandTile.Read).ToHashSet();
        // The importer removes the three first-visit footprints from its navigation grid.
        // Their underlying sand becomes available as soon as an object moves away.
        foreach (var obj in Map.Objects)
            land.UnionWith(EditCells(new(obj.Id, new(obj.X, obj.Y)), false));
        foreach (var expansion in Map.Economy.Expansions.Take(State.Expansion))
            land.UnionWith(expansion.Extra.Select(IslandTile.Read));
        return land;
    }

    private void RebuildIslandOccupancy()
    {
        walkable.Clear();
        walkable.UnionWith(BaseIslandLand());
        State.Cacti = (State.Cacti ?? []).Where(walkable.Contains).Distinct().ToList();
        State.FlippedCacti.RemoveAll(t => !State.Cacti.Contains(t));
        buildings.Clear();
        decorCells.Clear();
        foreach (var (target, flip) in EditObjects())
        {
            var cells = EditCells(target, flip).ToHashSet();
            if (BlocksWalkEdit(target.Id)) walkable.ExceptWith(cells);
            if (target.Id is 30001 or 30002 || IsShopId(target.Id))
            {
                var original = Map.Objects.FirstOrDefault(o => o.Id == target.Id);
                int w, h;
                string art, name;
                if (IsShopId(target.Id))
                {
                    var b = Blueprint(target.Id);
                    (art, name, w, h) = (b.Art, b.Name, b.PixelsWide, b.PixelsHigh);
                }
                else (art, name, w, h) = (original!.Art, original.Name, original.Width, original.Height);
                var (sx, sy) = EditSize(target.Id);
                var p = target.Site.Center;
                var edges = cells.SelectMany(t => t.Neighbors()).Where(t => !cells.Contains(t)).Distinct()
                    .Select(t => new[] { t.X, t.Y }).ToArray();
                buildings.Add(new(target.Id, name, art, (int)Math.Round(p.X - (float)w * (flip ? sx : sy) / (sx + sy)),
                    (int)p.Y + 15 - h, w, h, p.Y - 7.5f * (sx + sy - 2), edges, target.Site.X, target.Site.Y));
            }
            else decorCells.UnionWith(cells);
        }
    }

    private bool CanPutEdit(int id, IslandTile dest, bool flip, IslandEditTarget? source)
    {
        if (source.HasValue && !IsEditTarget(source.Value)) return false;
        if (flip && id is >= 14067 and < 14071) return false;
        var cells = EditCells(new(id, dest), flip).ToHashSet();
        int layer = EditLayer(id);
        var land = BaseIslandLand();
        if (!cells.IsSubsetOf(layer == 36 ? aquatic : land)) return false;
        int[] bounds = Visible;
        if (cells.Any(t => t.Center.X < bounds[0] || t.Center.Y < bounds[1] ||
                           t.Center.X >= bounds[2] || t.Center.Y >= bounds[3])) return false;
        bool blocksWalking = BlocksWalkEdit(id);
        if (blocksWalking && cells.Contains(IslandTile.Read(Map.Spawn))) return false;
        foreach (var (other, otherFlip) in EditObjects())
        {
            if (source == other) continue;
            int otherLayer = EditLayer(other.Id);
            var occupied = EditCells(other, otherFlip);
            // Road tiles and overlying objects occupy distinct slots in the original map.
            if ((layer == 4) == (otherLayer == 4) && cells.Overlaps(occupied)) return false;
            if (BlocksWalkEdit(other.Id)) land.ExceptWith(occupied);
        }
        if (!blocksWalking) return true;
        land.ExceptWith(cells);
        if (land.Count == 0 || Buildings.Any(b => source != new IslandEditTarget(b.Id, new(b.X,b.Y)) &&
            !b.Approach.Any(p => land.Contains(IslandTile.Read(p))))) return false;
        var reachable = Search(land, IslandTile.Read(Map.Spawn), null, out _);
        return reachable.Count == land.Count && cells.SelectMany(c => c.Neighbors()).Any(land.Contains);
    }

    internal bool CanMoveEdit(IslandEditTarget target, IslandTile dest, bool flip) => CanPutEdit(target.Id, dest, flip, target);

    internal bool MoveEdit(IslandEditTarget target, IslandTile dest, bool flip)
    {
        if (!CanMoveEdit(target, dest, flip)) return false;
        if (target.Id is 30001 or 30002 or 32031) State.FacilityEdits[target.Id] = new(dest, flip);
        else if (IsShopId(target.Id))
        {
            var shop = FindEditShop(target)!;
            shop.Site = dest;
            shop.Flipped = flip;
        }
        else if (target.Id == 32020)
        {
            State.Cacti[State.Cacti.IndexOf(target.Site)] = dest;
            State.FlippedCacti.Remove(target.Site);
            if (flip) State.FlippedCacti.Add(dest);
        }
        else
        {
            int index = State.Decor.FindIndex(d => d.Id == target.Id && d.Site == target.Site);
            State.Decor[index] = State.Decor[index] with { Site = dest, Flipped = flip };
        }
        ApplyIslandEdit();
        return true;
    }

    private void ApplyIslandEdit()
    {
        Cancel();
        ClearPendingPlacement();
        RebuildIslandOccupancy();
        if (!walkable.Contains(current))
            current = walkable.MinBy(t => Vector2.DistanceSquared(t.Center, current.Center));
        Position = current.Center;
    }

    internal bool CanStoreEdit(IslandEditTarget target) => IsEditTarget(target) && decorTypes.TryGetValue(target.Id, out var d) &&
        (d.StoreAble & 1) != 0 && (d.Limit == 0 || d.GameId > 0) &&
        !State.Decor.Any(placed => placed.Id == target.Id && placed.Site == target.Site && placed.ConstructionReady > 0);

    internal bool StoreEdit(IslandEditTarget target, bool all = false)
    {
        if (!HasIslandWarehouse || !CanStoreEdit(target)) return false;
        var targets = all ? EditObjects().Select(o => o.Target).Where(t => t.Id == target.Id && CanStoreEdit(t)).ToArray() : [target];
        int old = State.IslandGoods.GetValueOrDefault(target.Id);
        if (old > int.MaxValue - targets.Length) return false;
        foreach (var t in targets) RemoveEditObject(t);
        State.IslandGoods[target.Id] = old + targets.Length;
        ApplyIslandEdit();
        return true;
    }

    internal bool CanDeleteEdit(IslandEditTarget target) => IsEditTarget(target) &&
        (IsShopId(target.Id) || decorTypes.TryGetValue(target.Id, out var d) && d.Destroyable);

    internal bool DeleteEdit(IslandEditTarget target)
    {
        if (!CanDeleteEdit(target)) return false;
        RemoveEditObject(target);
        ApplyIslandEdit();
        return true;
    }

    private void RemoveEditObject(IslandEditTarget target)
    {
        if (target.Id == 32020)
        {
            State.Cacti.Remove(target.Site);
            State.FlippedCacti.Remove(target.Site);
        }
        else if (FindEditShop(target) is {} shop)
        {
            if (shop.Starter) State.MelonReady = 0;
            State.Shops.Remove(shop);
        }
        else State.Decor.RemoveAll(d => d.Id == target.Id && d.Site == target.Site);
    }

    internal bool CanPlaceWarehouse(int id, IslandTile site, bool flip) => HasIslandWarehouse &&
        State.IslandGoods.GetValueOrDefault(id) > 0 && decorTypes.TryGetValue(id, out var d) &&
        !AtDecorLimit(d) && CanPutEdit(id, site, flip, null);

    internal bool PlaceWarehouse(int id, IslandTile site, bool flip)
    {
        if (!CanPlaceWarehouse(id, site, flip)) return false;
        if (--State.IslandGoods[id] == 0) State.IslandGoods.Remove(id);
        if (id == 32020)
        {
            State.Cacti.Add(site);
            if (flip) State.FlippedCacti.Add(site);
        }
        else
        {
            var decor = Decor(id);
            State.Decor.Add(new(id, site, flip,
                ProductionReady: decor.HasScheduledOutput ? clock() + decor.CooldownSeconds : null));
        }
        ApplyIslandEdit();
        return true;
    }

    internal int IslandReclaimPrice(int id)
    {
        if (!decorTypes.TryGetValue(id, out var d)) return 0;
        if (d.Coins > 0) return Math.Max(1, (int)(d.Coins * .3f));
        return d.Shells > 0 ? checked(d.Shells * 30) : 0;
    }

    internal int SellIslandGoods(IReadOnlyDictionary<int, int> basket)
    {
        if (!HasIslandWarehouse || basket.Count == 0) return 0;
        long price = 0;
        foreach (var (id, quantity) in basket)
        {
            int unit = IslandReclaimPrice(id);
            if (unit == 0 || quantity <= 0 || quantity > State.IslandGoods.GetValueOrDefault(id)) return 0;
            price += (long)unit * quantity;
            if (price > int.MaxValue - State.Coins) return 0;
        }
        foreach (var (id, quantity) in basket)
        {
            State.IslandGoods[id] -= quantity;
            if (State.IslandGoods[id] == 0) State.IslandGoods.Remove(id);
        }
        ChangeBalance(coins: (int)price);
        return (int)price;
    }
}
