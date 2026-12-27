using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using MoleWorld.Simulation;

namespace MoleWorld.Client.Regions;

internal readonly record struct IslandTile(int X, int Y)
{
    internal Vector2 Center => new(30 + 30 * X, 30 + 30 * Y - 15 * (X & 1));
    internal IEnumerable<IslandTile> Neighbors()
    {
        int other = Y + ((X & 1) == 0 ? 1 : -1);
        yield return new(X - 1, Y);
        yield return new(X + 1, Y);
        yield return new(X - 1, other);
        yield return new(X + 1, other);
    }
    internal static IslandTile Read(int[] pair) => new(pair[0], pair[1]);
}

internal sealed record IslandPatch(string Art, int X, int Y, int W, int H);
internal sealed record IslandObject(int Id, string Name, string Art, int Left, int Top, int Width, int Height,
    float Depth, int[][] Approach, int X, int Y);
internal sealed record IslandRules(int HouseGold, int HouseXp, int HouseSeconds, int CactusCost, int CactusValue,
    int CactusXp, int FirstQuestXp, int CactusQuestCount, int CactusQuestXp, int CactusQuestValue,
    int CactusQuestPotato, int MelonCost, int MelonSeconds, int MelonGold, int MelonXp);
internal sealed record IslandMap(int Width, int Height, int[] Visible, IslandPatch[] Terrain, IslandPatch Plane,
    IslandObject[] Objects, int[][] Walkable, int[] Spawn, IslandRules Rules, IslandEconomy Economy);

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(IslandMap))]
[JsonSerializable(typeof(IslandSave))]
internal sealed partial class IslandJson : JsonSerializerContext;

internal sealed partial class IslandSave
{
    public int Popularity { get; set; }
    public bool HasCollected { get; set; }
    public bool CactusQuestDone { get; set; }
    public bool HasWorker { get; set; }
    public long HouseReady { get; set; }
    public long MelonReady { get; set; }
    public IslandTile? Position { get; set; }
    public List<IslandTile> Cacti { get; set; } = [];
}

internal sealed partial class GoldenIslandGame
{
    internal Func<FormattableString, string> FormatMessage { get; init; } = static message => message.ToString();

    private readonly HashSet<IslandTile> walkable;
    private readonly Queue<IslandTile> path = new();
    private readonly IslandRules rules;
    private Action? onArrival;
    private IslandTile current;

    internal GoldenIslandGame(IslandMap map, string? save, int manorExperience = 0, Func<long>? clock = null,
        string? visitorEstate = null, FarmGame? account = null)
    {
        Map = map;
        rules = map.Rules;
        walkable = map.Walkable.Select(IslandTile.Read).ToHashSet();
        try { State = string.IsNullOrWhiteSpace(save) ? new() : JsonSerializer.Deserialize(save, IslandJson.Default.IslandSave) ?? new(); }
        catch (JsonException) { State = new(); }
        this.clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        this.visitorEstate = visitorEstate;
        visitorExperience = manorExperience;
        FirstOwnerVisit = string.IsNullOrWhiteSpace(save) ||
            State.SharedAccount && State.AchievementVersion == 0 && State.Story == null && !State.HasCollected;
        State.Account = account;
        if (account != null) State.SharedAccount = true;
        State.Decor ??= [];
        State.GuestShellTrees ??= [];
        State.ShellTreeWateringExperience ??= [];
        if (visitorEstate == null)
        {
            InitializeEconomy(manorExperience);
            RestoreOnlineReward();
        }
        current = State.Position is { } saved && walkable.Contains(saved) ? saved : IslandTile.Read(map.Spawn);
        if (!walkable.Contains(current)) current = walkable.MinBy(tile => Vector2.DistanceSquared(tile.Center,current.Center));
        Position = current.Center;
    }

    internal IslandMap Map { get; }
    internal IslandSave State { get; }
    internal bool FirstOwnerVisit { get; }
    internal Vector2 Position { get; private set; }
    internal bool Walking => path.Count != 0;
    internal bool BackFacing { get; private set; }
    internal bool Flip { get; private set; }
    internal bool Planting { get; private set; }
    internal string Status { get; private set; } = "点击岛上的建筑，或点击沙地步行。";
    internal string Task => !State.HasCollected ? "点击布兰的家，获得1次收益！" :
        !State.CactusQuestDone ? FormatMessage($"购买4个仙人球！　{State.TaskProgress} / {rules.CactusQuestCount}") :
        CurrentQuest?.Tip ?? "布兰交给你的 91 项任务已完成";

    internal string ExportSave()
    {
        if (visitorEstate == null) State.Position = current;
        return JsonSerializer.Serialize(State, IslandJson.Default.IslandSave);
    }

    internal void Step(double seconds)
    {
        float distance = (float)Math.Clamp(seconds, 0, 1) * 210;
        while (path.TryPeek(out var next))
        {
            var drift = next.Center - Position;
            float length = drift.Length();
            BackFacing = drift.Y < 0;
            Flip = drift.X < 0;
            if (length > distance)
            {
                Position += drift * (distance / length);
                return;
            }
            current = path.Dequeue();
            Position = current.Center;
            distance -= length;
        }
        var action = onArrival;
        onArrival = null;
        action?.Invoke();
    }

    internal void ToBuilding(IslandObject obj, Func<long> now)
    {
        if (PendingShipGift != 0) CancelPlacement();
        Planting = false;
        PendingBuild = null;
        Route(obj.Approach.Select(IslandTile.Read), () =>
        {
            var store = State.Shops.FirstOrDefault(s => s.Site == new IslandTile(obj.X,obj.Y));
            if (store != null) Trade(store, now());
            else if (obj.Id == 30002) CollectHouse(now());
            else AdvanceTimers(now());
        });
    }

    internal void TogglePlanting(bool fromStore = false)
    {
        bool wasPlanting = Planting;
        CancelPlacement();
        pendingSouvenir = !fromStore && Stock(32020) > 0;
        bool affordable = pendingSouvenir || State.Coins >= rules.CactusCost;
        Planting = !wasPlanting && affordable;
        Status = Planting ? "点一块空沙地摆放仙人球。" :
            affordable ? "已取消摆放。" : FormatMessage($"一个仙人球需要 {rules.CactusCost} 摩尔豆。");
    }

    internal void ToPoint(Vector2 point)
    {
        var choices = PendingDecor?.Kind == 36 ? aquatic : PendingPlacementId != 0 ? BaseIslandLand() : walkable;
        if (choices.Count == 0) return;
        var chosen = choices.MinBy(t => Vector2.DistanceSquared(point, t.Center));
        if (Vector2.DistanceSquared(chosen.Center, point) > 32 * 32)
        {
            Status = "这块区域暂时无法通行。";
            return;
        }
        if (PendingPlacementId != 0) ConfirmPlacement(chosen, false);
        else Route([chosen], null);
    }

    private bool ConfirmCactus(IslandTile site, bool flip)
    {
        if (PendingShipGift == 32020)
        {
            if (!State.Cargo.Remove(32020)) return false;
        }
        else if (pendingSouvenir)
        {
            if (Stock(32020) == 0) return false;
            State.Souvenirs[32020]--;
        }
        else if (State.Coins < rules.CactusCost) return false;

        State.Cacti.Add(site);
        if (flip) State.FlippedCacti.Add(site);
        if (PendingShipGift != 32020 && !pendingSouvenir) ChangeBalance(coins: -rules.CactusCost);
        var decor = Decor(32020);
        Status = FormatMessage($"已放置{decor.Name}。");
        Credit("building", decor.Id);
        RecordDaily("building", decor.Id, clock());
        CreditCompletedDecor(decor, clock(), pendingSouvenir);
        return true;
    }

    internal void Cancel()
    {
        // Commit the last fully reached tile so saves always restore a valid tile.
        path.Clear();
        onArrival = null;
        Position = current.Center;
    }

    private void Route(IEnumerable<IslandTile> targets, Action? arrival)
    {
        Cancel();
        var goals = targets.Where(walkable.Contains).ToHashSet();
        var previous = Search(walkable,current,goals,out var end);
        if (end is not { } reached)
        {
            Status = "暂时找不到通往这里的路。";
            return;
        }
        AppendRoute(previous,current,reached,path);
        onArrival = arrival;
        if (!Walking) Step(0);
    }

    private static Dictionary<IslandTile,IslandTile> Search(HashSet<IslandTile> allowed, IslandTile start,
        HashSet<IslandTile>? goals, out IslandTile? reached)
    {
        var seen = new Dictionary<IslandTile,IslandTile> { [start] = start };
        var open = new Queue<IslandTile>();
        open.Enqueue(start);
        reached = null;
        while (open.TryDequeue(out var tile))
        {
            if (goals?.Contains(tile) == true) { reached = tile; break; }
            foreach (var neighbor in tile.Neighbors())
                if (allowed.Contains(neighbor) && seen.TryAdd(neighbor,tile)) open.Enqueue(neighbor);
        }
        return seen;
    }

    internal string Remaining(long seconds) => seconds >= 3600 ?
        FormatMessage($"{(seconds+3599)/3600} 小时。") : FormatMessage($"{Math.Max(1,(seconds+59)/60)} 分钟。");
}
