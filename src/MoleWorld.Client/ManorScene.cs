using Vector2 = System.Numerics.Vector2;
using System.Text.Json;
using MoleWorld.Simulation;
using WindEngine;

namespace MoleWorld.Client;

internal readonly record struct SceneSprite(string ImageId, Rect Bounds, bool Flip, float Depth, int ObjectId = 0,
    int Grade = 0, float Anchor = .5f, int Index = 0, Tile Site = default);
internal sealed record OriginalPlot(SceneSprite Sprite, int CropId);
internal readonly record struct BedView(Tile Tile, Vector2 Foot, float Depth, OriginalPlot? Original = null);

internal sealed class ManorScene
{
    internal required FarmMap Map { get; init; }
    internal required InitialEstateObject[] InitialObjects { get; init; }
    internal required SceneSprite[] Background { get; init; }
    internal required SceneSprite[] Ground { get; init; }
    internal required SceneSprite[] Objects { get; init; }
    internal required BedView[] Beds { get; init; }
    private readonly Dictionary<Tile, float> fixedCrossingDepths = [];
    private readonly Dictionary<Tile, float> placedCrossingDepths = [];
    internal required int TileWidth { get; init; }
    internal required int TileHeight { get; init; }
    internal BridgeSite? FirstBridge { get; init; }
    internal bool HasOriginalBridge { get; init; }
    internal int PixelWidth => (Map.Width + 1) * TileWidth / 2;
    internal int PixelHeight => (Map.Height + 1) * TileHeight;

    internal Vector2 Center(Tile t) => new((t.X + 1) * TileWidth / 2f,
        (t.Y + 1) * TileHeight - (t.X & 1) * TileHeight / 2f);
    internal Vector2 ActorFoot(Tile tile) => Center(tile) + new Vector2(0, TileHeight * .5f);

    internal Vector2 BedFoot(Tile site)
    {
        foreach (var bed in Beds)
            if (bed.Tile == site) return bed.Foot;
        return Center(site) + new Vector2(0, TileHeight * .5f);
    }

    internal void UpdateCrossingDepths(FarmGame game, BedView[] sites)
    {
        placedCrossingDepths.Clear();
        foreach (var site in sites)
        {
            int id = game.GetStructureId(site.Tile);
            if (!FarmGame.IsCrossing(id)) continue;
            foreach (Tile cell in game.CrossingTiles(site.Tile, id, game.IsFlipped(site.Tile)))
                placedCrossingDepths[cell] = site.Depth;
        }
    }

    internal float CrossingWalkDepth(Tile from, Tile to, float fallbackDepth)
    {
        bool OnDeck(Tile tile, out float depth) => placedCrossingDepths.TryGetValue(tile, out depth) ||
            fixedCrossingDepths.TryGetValue(tile, out depth);
        bool startsOnDeck = OnDeck(from, out float start);
        bool endsOnDeck = OnDeck(to, out float end);
        if (!startsOnDeck && !endsOnDeck) return fallbackDepth;

        // calcMoleZOrder samples both sides of a step's midpoint. At equal z the reordered
        // actor draws after the bridge, including on the high side of a wide deck.
        float depth = ((startsOnDeck ? start : Center(from).Y) + (endsOnDeck ? end : Center(to).Y)) * .5f;
        return MathF.BitIncrement(depth);
    }

    // Test each candidate's diamond around the pointer, including raised odd columns.
    internal Tile Pick(Vector2 w)
    {
        int column = (int)MathF.Floor(w.X * 2 / TileWidth) - 1;
        Tile best = default;
        float closest = float.MaxValue;
        for (int x = column - 1; x <= column + 2; x++)
        {
            int y = (int)MathF.Round(w.Y / TileHeight - 1 + (x & 1) * .5f);
            var candidate = new Tile(x, y);
            Vector2 offset = w - Center(candidate);
            float distance = MathF.Abs(offset.X / TileWidth) + MathF.Abs(offset.Y / TileHeight);
            if (distance < closest) { closest = distance; best = candidate; }
        }
        return best;
    }

    internal static ManorScene Load(byte[] data)
    {
        using JsonDocument document = JsonDocument.Parse(data);
        JsonElement root = document.RootElement;
        static int Number(JsonElement e, string name) => (int)Math.Round(e.GetProperty(name).GetDouble());
        static float Scalar(JsonElement e, string name, float fallback) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : fallback;
        static Tile Grid(JsonElement e) => new(Number(e, "x"), Number(e, "y"));
        static SceneSprite Sprite(JsonElement e) => new(
            ManorContent.ManorPictureId(e.GetProperty("image").GetString()!),
            new Rect(Number(e, "left"), Number(e, "top"), Number(e, "w"), Number(e, "h")),
            e.TryGetProperty("flip", out var f) && f.ValueKind == JsonValueKind.True, Scalar(e, "depth", 0),
            e.TryGetProperty("objectId", out var id) ? id.GetInt32() : 0,
            e.TryGetProperty("source",out var source) ? (int)Scalar(source,"buildingState",4)-4 : 0,
            Scalar(e,"anchorX",.5f), (int)Scalar(e,"index",0), e.TryGetProperty("x", out _) ? Grid(e) : default);
        int width = Number(root, "tileWidth"), height = Number(root, "tileHeight");
        var sprites = root.GetProperty("sprites").EnumerateArray().ToArray();
        // The archived sprite uses the front tile, while gameplay addresses the plot by its centre.
        var plots = sprites.Where(s => s.GetProperty("layer").GetString() == "plot").Select(Sprite).ToDictionary(s => s.Site);
        var anchors = root.GetProperty("plots").EnumerateArray().ToDictionary(Grid,
            e => new Tile(Number(e, "baseX"), Number(e, "baseY")));
        var beds = root.GetProperty("plots").EnumerateArray().Select(e =>
        {
            var t = Grid(e);
            float centerX = (t.X + 1) * width * .5f, centerY = (t.Y + 1) * height - (t.X & 1) * height * .5f;
            return new BedView(t, new(Scalar(e, "footX", centerX), Scalar(e, "footY", centerY + height * .5f)),
                Scalar(e, "depth", centerY), new OriginalPlot(plots[anchors[t]], Number(e, "sourceCropId")));
        }).OrderBy(p => p.Depth).ToArray();
        var bridges = root.GetProperty("bridgeSites").EnumerateArray().Select(e =>
            new BridgeSite(Number(e, "id"), Grid(e), e.GetProperty("cells").EnumerateArray().Select(Grid).ToArray(),
                e.GetProperty("waterCells").EnumerateArray().Select(Grid).ToArray())).ToArray();
        var nativeCrossings = sprites.Select(e => new EstateDecoration(Grid(e), Number(e, "objectId")))
            .Where(e => FarmGame.IsCrossing(e.Id));
        var map = new FarmMap(Number(root, "width"), Number(root, "height"), Grid(root.GetProperty("spawn")),
            beds.Select(p => p.Tile), root.GetProperty("blocked").EnumerateArray().Select(Grid), anchors, bridges,
            root.TryGetProperty("initialDecor", out var decor) ? decor.EnumerateArray()
                .Select(e => new EstateDecoration(Grid(e), Number(e, "id"))) : [], firstRoadColumn: 8, mermaidSite: new(2, 22),
            water: Tiles("water"), clearableSnow: Tiles("clearableSnow"), fixedCrossings: Tiles("fixedCrossings"),
            southExpansion: root.TryGetProperty("sourceMap", out var source) && source.GetString() == "GameData.createDefaultMapData" ?
                SouthExpansion.Original : null, nativeCrossings: nativeCrossings);
        Tile[] Tiles(string name) => root.TryGetProperty(name, out var list) ? list.EnumerateArray().Select(Grid).ToArray() : [];
        var scene = new ManorScene
        {
            Map = map, TileWidth = width, TileHeight = height, Beds = beds,
            InitialObjects = root.TryGetProperty("initialObjects", out var initial) ?
                initial.EnumerateArray().Select(e => new InitialEstateObject(Grid(e), Number(e, "id"),
                    (int)Scalar(e, "cropId", 0), (int)Scalar(e, "buildingState", 0), Number(e, "ageSeconds"))).ToArray() : [],
            FirstBridge = bridges.FirstOrDefault(b => b.Id == FarmGame.FirstBridgeId),
            HasOriginalBridge = sprites.Any(e => Number(e, "objectId") == FarmGame.FirstBridgeId),
            Background = root.GetProperty("backgrounds").EnumerateArray().Select(Sprite).ToArray(),
            Ground = sprites.Where(s => s.GetProperty("layer").GetString() == "ground").Select(Sprite).ToArray(),
            Objects = sprites.Where(s => s.GetProperty("layer").GetString() == "object").Select(Sprite)
                .OrderBy(s => s.Depth).ToArray()
        };
        foreach (var entry in sprites)
        {
            int id = Number(entry, "objectId");
            if (!FarmGame.IsCrossing(id) || id == FarmGame.FirstBridgeId) continue;
            var item = ManorCatalog.Default.FindItem(id)!;
            foreach (Tile cell in map.Footprint(Grid(entry), item, entry.GetProperty("flip").GetBoolean()))
                scene.fixedCrossingDepths[cell] = Scalar(entry, "depth", 0);
        }
        return scene;
    }
}
