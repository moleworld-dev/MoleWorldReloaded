namespace MoleWorld.Simulation;

public readonly record struct Tile(int X, int Y);
public readonly record struct EstateDecoration(Tile Site, int Id);
public sealed record BridgeSite(int Id, Tile Front, IReadOnlyList<Tile> Cells, IReadOnlyList<Tile>? WaterCells = null);
public sealed record SouthExpansion(int TileHeight, int InitialVisibleHeight, int InitialWalkHeight, int ExtendedWalkHeight)
{
    // Global.setGlobalParameters and VillageLayer.setAreas/curWalkableArea in the iPad client.
    public static SouthExpansion Original { get; } = new(30, 795, 760, 1060);
    internal long CenterY(Tile tile) => (2 + FarmMap.HalfRow(tile)) * TileHeight / 2;
}

public sealed class FarmMap
{
    private readonly HashSet<Tile> beds;
    private readonly HashSet<Tile> obstacles;
    private readonly Dictionary<Tile, Tile>? anchors;
    private readonly Dictionary<Tile, BridgeSite> bridges;
    private readonly HashSet<Tile> riverCrossings;
    private readonly HashSet<Tile> unbridgedWater;
    internal static readonly Tile[] Directions = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];

    public FarmMap(int width, int height, Tile spawn, IEnumerable<Tile> plots, IEnumerable<Tile>? blocked = null,
        IReadOnlyDictionary<Tile, Tile>? siteAnchors = null, IEnumerable<BridgeSite>? bridgeSites = null,
        IEnumerable<EstateDecoration>? initialDecorations = null, int firstRoadColumn = 0, Tile? mermaidSite = null,
        IEnumerable<Tile>? water = null, IEnumerable<Tile>? clearableSnow = null, IEnumerable<Tile>? fixedCrossings = null,
        SouthExpansion? southExpansion = null, IEnumerable<EstateDecoration>? nativeCrossings = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        _ = checked(width * height);
        Width = width;
        Height = height;
        SouthExpansion = southExpansion;
        beds = new HashSet<Tile>(plots);
        obstacles = blocked is null ? [] : new HashSet<Tile>(blocked);
        anchors = siteAnchors?.ToDictionary();
        bridges = (bridgeSites ?? []).ToDictionary(site => site.Front);
        riverCrossings = bridges.Values.SelectMany(site => site.Cells).ToHashSet();
        unbridgedWater = bridges.Values.SelectMany(site => site.WaterCells ?? site.Cells).ToHashSet();
        if (bridges.Values.Any(site => !Contains(site.Front) || site.Cells.Count == 0 || !site.Cells.Contains(site.Front)) ||
            riverCrossings.Any(cell => !Contains(cell)) || !unbridgedWater.IsSubsetOf(riverCrossings))
            throw new ArgumentException("Invalid bridge reservation.", nameof(bridgeSites));
        if (anchors != null && (anchors.Count != beds.Count || anchors.Any(p => !beds.Contains(p.Key) || !Contains(p.Value))))
            throw new ArgumentException("Each plot needs an in-bounds front anchor.", nameof(siteAnchors));
        if (beds.Any(tile => !Contains(tile)) || obstacles.Any(tile => !Contains(tile)))
            throw new ArgumentException("Map features must lie inside the map.");
        if (IsBlocked(spawn))
            throw new ArgumentException("Spawn must be on a walkable tile.", nameof(spawn));
        Spawn = spawn;
        InitialDecorations = initialDecorations?.ToArray() ?? [];
        FirstRoadColumn = firstRoadColumn;
        MermaidSite = mermaidSite;
        Water = water?.ToHashSet() ?? [];
        ClearableSnow = clearableSnow?.ToHashSet() ?? [];
        FixedCrossings = fixedCrossings?.ToHashSet() ?? [];
        NativePlacementRegions = nativeCrossings?.Aggregate(1, (mask, crossing) => mask | CrossingRegionFlag(crossing.Site, crossing.Id)) ?? 0;
        Plots = Array.AsReadOnly(beds.OrderBy(tile => tile.Y).ThenBy(tile => tile.X).ToArray());
    }

    public int Width { get; }
    public int Height { get; }
    public SouthExpansion? SouthExpansion { get; }
    public Tile Spawn { get; }
    public IReadOnlyList<Tile> Plots { get; }
    internal IReadOnlyList<EstateDecoration> InitialDecorations { get; }
    internal int FirstRoadColumn { get; }
    public Tile? MermaidSite { get; }
    internal IReadOnlySet<Tile> Water { get; }
    internal IReadOnlySet<Tile> ClearableSnow { get; }
    internal IReadOnlySet<Tile> FixedCrossings { get; }
    internal int NativePlacementRegions { get; }
    public bool Contains(Tile tile) => (uint)tile.X < (uint)Width && (uint)tile.Y < (uint)Height;
    public bool IsPlot(Tile tile) => beds.Contains(tile);
    public IReadOnlyCollection<BridgeSite> BridgeSites => bridges.Values;
    public bool IsBlocked(Tile tile) => !Contains(tile) || obstacles.Contains(tile) || unbridgedWater.Contains(tile) || beds.Contains(tile);
    internal bool IsTerrainBlocked(Tile tile) => !Contains(tile) || obstacles.Contains(tile) || riverCrossings.Contains(tile);
    internal bool IsWalkTerrainBlocked(Tile tile) => !Contains(tile) || obstacles.Contains(tile) || unbridgedWater.Contains(tile);
    internal bool IsBridgeSite(Tile tile, int id) => bridges.TryGetValue(tile, out var bridge) && bridge.Id == id;
    internal bool IsReservedBridgeCell(Tile tile) => riverCrossings.Contains(tile);

    public Tile[] Footprint(Tile site, CatalogItem item, bool flipped = false)
    {
        if (IsBridgeSite(site, item.Id)) return bridges[site].Cells.ToArray();
        if (anchors is null && IsPlot(site)) return [site];
        return DiamondArea(FrontOf(site), Math.Max(1, flipped ? item.SizeX : item.SizeY), Math.Max(1, flipped ? item.SizeY : item.SizeX));
    }

    internal Tile FrontOf(Tile site) => anchors?.GetValueOrDefault(site, site) ?? site;

    internal static int CrossingRegionFlag(Tile front, int id) => id == FarmGame.HighlandStepsId ? 8 : front.X - 36 < 50 ? 2 : 4;

    internal int NativePlacementRegionFlag(Tile front)
    {
        // Map.setBkgTiles stores the last column for each row. The scene importer adds 36 to native columns.
        ReadOnlySpan<byte> leftRiver = [67, 67, 67, 67, 66, 65, 65, 65, 63, 63, 61, 60, 59, 59, 59, 60, 61, 62,
            64, 66, 66, 66, 66, 66, 65, 63, 62, 62, 62, 63, 64, 64, 68, 69, 70, 70];
        ReadOnlySpan<byte> rightRiver = [106, 106, 107, 107, 107, 106, 105, 106, 108, 110, 110, 111, 112, 112, 111,
            111, 111, 110, 110, 109, 108, 107, 106, 105, 104, 104, 104, 104, 106, 108, 109, 110, 111, 111, 111, 111];
        ReadOnlySpan<byte> highland = [139, 139, 139, 139, 138, 138, 138, 138, 138, 138, 139, 139, 139, 139, 138,
            138, 138, 138, 138, 138, 139, 139, 139, 139, 138, 138, 138, 138, 138, 138, 139, 139, 139, 139, 138, 138];
        ReadOnlySpan<byte> snowfield = [164, 166, 168, 168, 170, 170, 171, 169, 169, 170, 170, 169, 168, 168, 168,
            170, 170, 169, 170, 170, 169, 169, 170, 168, 169, 168, 168, 169, 170, 170, 169, 170, 170, 170, 169, 169];
        int row = Math.Min(front.Y, 35), column = front.X;
        if (column < FirstRoadColumn) return 0;
        if (column < leftRiver[row]) return 2;
        if (column < rightRiver[row]) return 1;
        if (column < highland[row]) return 4;
        return column < snowfield[row] ? 8 : 16;
    }

    internal static Tile[] DiamondArea(Tile front, int width, int height)
    {
        var result = new Tile[width * height];
        int index = 0;
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                result[index++] = new(front.X + x - y, front.Y - (x + y + (front.X & 1)) / 2);
        return result;
    }

    internal int Index(Tile tile) => tile.Y * Width + tile.X;
    internal Tile At(int index) => new(index % Width, index / Width);
    // Odd columns are raised by half a row. Each diamond shares two edges on either side.
    public static Tile Neighbor(Tile tile, int horizontal, int vertical)
    {
        int rowOffset = (tile.X & 1) == 0 ? (vertical > 0 ? 1 : 0) : (vertical < 0 ? -1 : 0);
        return new(tile.X + horizontal, tile.Y + rowOffset);
    }

    internal static long HalfRow(Tile tile) => 2L * tile.Y - (tile.X & 1);
    internal static long Distance(Tile a, Tile b) =>
        Math.Max(Math.Abs((long)a.X - b.X), Math.Abs(HalfRow(a) - HalfRow(b)));
}

// Breadth-first order also breaks ties between equally close interaction points by walking distance.
internal sealed class WalkSearch
{
    private readonly FarmMap map;
    private readonly int[] parent;
    private readonly int[] distance;
    private readonly List<int> visited = [];

    public WalkSearch(FarmMap map, Tile start, Func<Tile, bool> isBlocked)
    {
        this.map = map;
        parent = new int[map.Width * map.Height];
        distance = new int[parent.Length];
        Array.Fill(parent, -1);
        int root = map.Index(start);
        parent[root] = root;
        visited.Add(root);
        for (int i = 0; i < visited.Count; i++)
        {
            int index = visited[i];
            Tile current = map.At(index);
            foreach (Tile direction in FarmMap.Directions)
            {
                Tile next = FarmMap.Neighbor(current, direction.X, direction.Y);
                if (isBlocked(next)) continue;
                int child = map.Index(next);
                if (parent[child] >= 0) continue;
                parent[child] = index;
                distance[child] = distance[index] + 1;
                visited.Add(child);
            }
        }
    }

    public Tile ClosestFloor(Tile target)
    {
        int targetIndex = map.Index(target);
        if (parent[targetIndex] >= 0) return target;
        int best = visited[0];
        long bestDistance = FarmMap.Distance(map.At(best), target);
        foreach (int index in visited)
        {
            long d = FarmMap.Distance(map.At(index), target);
            if (d >= bestDistance) continue;
            bestDistance = d;
            best = index;
        }
        return map.At(best);
    }

    public bool CanReach(Tile tile) => map.Contains(tile) && parent[map.Index(tile)]>=0;

    public bool TryApproach(Tile[] footprint, out Tile destination, out int steps)
    {
        destination = default;
        steps = int.MaxValue;
        foreach (Tile part in footprint)
        foreach (Tile direction in FarmMap.Directions)
        {
            Tile adjacent = FarmMap.Neighbor(part, direction.X, direction.Y);
            if (!map.Contains(adjacent) || Array.IndexOf(footprint, adjacent) >= 0) continue;
            int index = map.Index(adjacent);
            if (parent[index] < 0 || distance[index] >= steps) continue;
            steps = distance[index];
            destination = adjacent;
        }
        return steps != int.MaxValue;
    }

    public Stack<Tile> PathTo(Tile end)
    {
        var result = new Stack<Tile>();
        for (int index = map.Index(end); parent[index] != index; index = parent[index])
            result.Push(map.At(index));
        return result;
    }
}
