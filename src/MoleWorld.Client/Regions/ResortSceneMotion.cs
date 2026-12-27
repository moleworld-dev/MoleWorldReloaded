using WindEngine.Graphics.Drawing;
using System.Globalization;
using System.Text.Json;
using MoleWorld.Client.Animation;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed class ResortSceneMotion
{
    private sealed record Clip(ASpriteSheet Sheet, int Action);
    private readonly Dictionary<string, Clip> clips = new(StringComparer.Ordinal);
    private readonly Dictionary<int, Vector2> shopOrigins = [];
    private readonly Vector2 plane;
    private readonly (Vector2 Position, Clip Clip)[] waves;
    internal ResortResident[] Residents { get; }

    internal ResortSceneMotion(ManorContent content, GoldenIslandGame? game = null)
    {
        using var doc = JsonDocument.Parse(content.Data("ResortSceneMotion"));
        var data = doc.RootElement;
        var sheets = new Dictionary<string, ASpriteSheet>(StringComparer.Ordinal);
        foreach (var entry in data.GetProperty("bindings").EnumerateObject())
        {
            string name = entry.Value.GetProperty("sheet").GetString()!;
            if (!sheets.TryGetValue(name, out var sheet))
            {
                using var stream = new MemoryStream(content.Data(name+"Motion"), false);
                sheet = ASpriteSheet.Load(stream, content.Picture(name));
                sheets.Add(name, sheet);
            }
            clips.Add(entry.Name, new(sheet, entry.Value.GetProperty("action").GetInt32()));
        }
        foreach (var entry in data.GetProperty("shopBase").EnumerateObject())
            shopOrigins.Add(int.Parse(entry.Name, CultureInfo.InvariantCulture), Point(entry.Value));
        plane = Point(data.GetProperty("plane"));
        waves = data.GetProperty("waves").EnumerateArray()
            .Select(p => (Point(p), clips[p[2].GetInt32() == 0 ? "surf" : "surf2"])).ToArray();
        Residents = game == null ? [] : data.GetProperty("people").EnumerateArray()
            .Select(p => new ResortResident(game, p.GetProperty("id").GetInt32(), p.GetProperty("ground").GetInt32()))
            .ToArray();
    }

    private static Vector2 Point(JsonElement pair) => new(pair[0].GetInt32(), pair[1].GetInt32());

    internal void DrawCoast(DrawingContext g, Vector2 camera, double elapsed)
    {
        foreach (var wave in waves) Draw(g, wave.Clip, elapsed, wave.Position-camera);
        Draw(g, clips["plane"], elapsed, plane-camera, true);
    }

    internal void DrawShop(DrawingContext g, IslandShop shop, int left, int top, Vector2 camera, double elapsed, long now, bool flip=false, int width=0)
    {
        int busy = shop.SaleReady > now && !shop.SaleFinished ? 1 : 0;
        var clip = clips[$"{shop.Id}_{Math.Clamp(shop.Level,1,4)}_{busy}"];
        var origin=shopOrigins[shop.Id];
        Draw(g,clip,elapsed,new Vector2(flip ? left+width+origin.X : left-origin.X,top-origin.Y)-camera,flip);
    }

    internal NpcPose ResidentPose(ResortResident resident, double elapsed)
    {
        string name = resident.ClipName;
        var clip = clips[name];
        return new(clip.Sheet, clip.Action, resident.Greeting ? resident.GreetingTime : elapsed,
            resident.Flip, name != resident.GreetingClip, new(0, -resident.Ground), !resident.Greeting);
    }

    internal void Greet(ResortResident resident)
    {
        var clip = clips[resident.GreetingClip];
        resident.Greet(clip.Sheet.DurationSeconds(clip.Action));
    }

    private static void Draw(DrawingContext g, Clip clip, double elapsed, Vector2 pos, bool flip = false) =>
        clip.Sheet.Draw(g, clip.Action, elapsed, pos.X, pos.Y, flipX: flip);
}

internal sealed class ResortResident
{
    private readonly Random random;
    private readonly string[] clips;
    private readonly Queue<IslandTile> route = new();
    private IslandTile current;
    private double idleSeconds;
    private bool back;
    private double greetingLength;
    internal double? PromptStarted { get; set; }
    internal bool Greeting => greetingLength > 0;
    internal double GreetingTime { get; private set; }
    internal int Ground { get; }
    internal int Id { get; }
    internal Vector2 Position { get; private set; }
    internal bool Flip { get; private set; }
    internal string ClipName => clips[Greeting || route.Count == 0 ? 1 : back ? 2 : 0];
    internal string GreetingClip => clips[1];

    internal ResortResident(GoldenIslandGame game, int id, int ground)
    {
        Id = id;
        Ground = ground;
        random = new Random(id);
        clips = [$"{id}_0", $"{id}_1", $"{id}_2"];
        current = game.ResidentDestination(random);
        Position = current.Center;
        Rest();
    }

    internal void Greet(double duration)
    {
        if (Greeting) return;
        greetingLength = duration;
        GreetingTime = 0;
    }

    internal void Step(GoldenIslandGame game, double seconds)
    {
        if (!game.CanResidentWalk(current))
        {
            current = game.NearestResidentTile(Position);
            Position = current.Center;
            route.Clear();
            Rest();
        }
        double time = Math.Clamp(seconds, 0, 1);
        if (Greeting)
        {
            GreetingTime += time;
            if (GreetingTime >= greetingLength) greetingLength = 0;
            return;
        }
        if (route.Count == 0)
        {
            idleSeconds -= time;
            if (idleSeconds > 0) return;
            game.ResidentRoute(current, game.ResidentDestination(random), route);
            if (route.Count == 0) { Rest(); return; }
        }
        float distance = (float)time * 47;
        while (route.TryPeek(out var next))
        {
            if (!game.CanResidentWalk(next))
            {
                Position = current.Center;
                route.Clear();
                break;
            }
            var delta = next.Center-Position;
            float length = delta.Length();
            if (length > 0)
            {
                Flip = delta.X < 0;
                back = delta.Y < 0;
                if (length > distance) { Position += delta*(distance/length); return; }
            }
            current = route.Dequeue();
            Position = current.Center;
            distance -= length;
        }
        Rest();
    }

    private void Rest() => idleSeconds = .8 + random.NextDouble()*2;
}

internal sealed partial class GoldenIslandGame
{
    internal bool CanResidentWalk(IslandTile tile) => walkable.Contains(tile);
    internal IslandTile ResidentDestination(Random random) => walkable.ElementAt(random.Next(walkable.Count));
    internal IslandTile NearestResidentTile(Vector2 position) =>
        walkable.MinBy(t => Vector2.DistanceSquared(t.Center, position));

    internal void ResidentRoute(IslandTile from, IslandTile to, Queue<IslandTile> route) =>
        IslandRoute(walkable, from, to, route);

    internal static void IslandRoute(HashSet<IslandTile> land, IslandTile from, IslandTile to, Queue<IslandTile> route)
    {
        var parents = Search(land, from, [to], out var reached);
        if (reached is { } goal) AppendRoute(parents, from, goal, route);
    }

    private static void AppendRoute(Dictionary<IslandTile,IslandTile> parents, IslandTile from, IslandTile to,
        Queue<IslandTile> destination)
    {
        var steps = new Stack<IslandTile>();
        for (var tile = to; tile != from; tile = parents[tile]) steps.Push(tile);
        foreach (var step in steps) destination.Enqueue(step);
    }
}
