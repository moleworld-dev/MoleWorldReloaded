using System.Text.Json;
using WindEngine.Animation;
using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Scenery;

internal sealed partial class ManorScenery
{
    private readonly Random wildlifeRandom;
    private RiverFish[]? fish;
    private BirdFlock? birds;

    internal readonly record struct RiverPoint(Vector2 Position, Vector2 Scale, float Opacity)
    {
        internal static RiverPoint Read(JsonElement row) => new(new(row[0].GetSingle(), row[1].GetSingle()),
            row.GetArrayLength() == 2 ? Vector2.One : new(row[2].GetSingle(), row[3].GetSingle()),
            row.GetArrayLength() == 2 ? 255 : row[4].GetSingle());
    }

    // Both fish on a river share a closed, piecewise-linear path. Keep the original
    // per-vertex opacity and scale, including the invisible part under the waterfall.
    internal sealed class RiverPath
    {
        private readonly Path2D curve = new();
        private readonly float[] offsets;
        private readonly RiverPoint[] points;
        internal int Length => points.Length;
        internal RiverPoint this[int i] => points[i];

        internal RiverPath(JsonElement path)
        {
            points = path.EnumerateArray().Select(RiverPoint.Read).ToArray();
            offsets = new float[points.Length + 1];
            curve.MoveTo(points[0].Position);
            for (int i = 0; i < points.Length; i++)
            {
                curve.LineTo(points[(i + 1) % points.Length].Position);
                offsets[i + 1] = curve.Length;
            }
        }

        internal Vector2 Position(int from, float t) =>
            curve.GetPointAtDistance(offsets[from] + (offsets[from + 1] - offsets[from]) * t);

        // At a corner the tangent belongs to the next segment. Sample inside this leg,
        // so that a fish fading at its destination keeps its incoming heading.
        internal Vector2 Heading(int from) =>
            curve.GetTangentAtDistance((offsets[from] + offsets[from + 1]) * .5f);
    }

    // FishLayer.start: and swimToNext:data: use the distance of each leg, including
    // the transparent stretch under the waterfall, rather than a fixed time per point.
    private sealed class RiverFish(RiverPath path, Random random)
    {
        private readonly int speed = random.Next(40, 50);
        private int from, to, end, kind;
        private Vector2 direction;
        private double start, departure, arrival, restart;

        private void Start(double time)
        {
            start = time;
            kind = random.Next(3);
            int first = random.Next(path.Length - 1);
            do end = random.Next(path.Length - 1); while (Math.Abs(first - end) < 5);
            SwimFrom(first, time + .1);
        }

        private void SwimFrom(int index, double time)
        {
            from = index;
            direction = path.Heading(from);
            to = (from + 1) % path.Length;
            departure = time;
            arrival = time + Vector2.Distance(path[from].Position, path[to].Position) / speed;
            restart = to == end ? arrival + .2 + random.Next(5, 10) : double.PositiveInfinity;
        }

        internal void Draw(DrawingContext g, Image atlas, Vector2 camera, double time)
        {
            if (restart == 0) Start(time);
            while (time >= arrival && to != end) SwimFrom(to, arrival);
            if (time >= restart) Start(time);
            if (time >= arrival + .2) return;

            var a = path[from];
            var b = path[to];
            float t = (float)Math.Clamp((time - departure) / (arrival - departure), 0, 1);
            float fade = (float)Math.Min(1, Math.Min((time - start) / .1, (arrival + .2 - time) / .2));
            int opacity = (int)((a.Opacity + (b.Opacity - a.Opacity) * t) * fade);
            if (opacity <= 0) return;
            Vector2 at = path.Position(from, t) - camera;
            Vector2 scale = Vector2.Lerp(a.Scale, b.Scale, t) * .6f;
            Transform2D matrix = Transform2D.Identity;
            matrix.M00 = direction.Y * scale.X;
            matrix.M10 = -direction.X * scale.X;
            matrix.M01 = direction.X * scale.Y;
            matrix.M11 = direction.Y * scale.Y;
            int frame = 2 - Math.Abs(2 - (int)((time - start) * 6 % 4));
            g.Color = new Color(255, 255, 255, opacity);
            g.DrawImageMatrix(atlas, ref matrix,
                new(1 + frame * 28, 59 + kind * 54, 26, 52), at.X, at.Y);
        }
    }

    private RiverFish[] CreateFish()
    {
        using var doc = JsonDocument.Parse(content.Data("Scenery_fish_paths"));
        return doc.RootElement.EnumerateArray().SelectMany(path =>
        {
            var river = new RiverPath(path);
            return new RiverFish[] { new(river, wildlifeRandom), new(river, wildlifeRandom) };
        }).ToArray();
    }

    internal void DrawFish(DrawingContext g, Vector2 camera, double time)
    {
        g.PushState();
        g.ColorizeImages = true;
        var atlas = content.Picture("Scenery_ambient_wildlife");
        foreach (var swimmer in fish ??= CreateFish()) swimmer.Draw(g, atlas, camera, time);
        g.PopState();
    }

    internal void DrawBirds(DrawingContext g, Vector2 camera, Rect view, double time) =>
        (birds ??= new(wildlifeRandom)).Draw(g, content, camera, view, time);
}

internal sealed class BirdFlock(Random random)
{
    private readonly Bird[] birds = [new(random), new(random), new(random)];

    // Bird.randomInitPoint and startFly choose a fresh diagonal through the visible
    // part of the map for each of the three birds. Panning leaves the flight in world space.
    private sealed class Bird(Random random)
    {
        private Vector2 from, to;
        private float scale;
        private double start, duration, restart;

        private void Start(Rect view, Vector2 camera, double time)
        {
            const int margin = 80;
            scale = random.Next(6, 10) * .1f;
            var point = new Vector2(random.Next(view.Width), random.Next(view.Height));
            float dx = random.Next(2) == 0 ? 1 : -1;
            float left = dx > 0 ? point.X : view.Width - point.X;
            var direction = new Vector2(dx, -.5f);
            var origin = camera + new Vector2(view.X, view.Y) + point;
            from = origin - direction * Math.Min(left + margin, 2 * (view.Height - point.Y + margin));
            to = origin + direction * Math.Min(view.Width - left + margin, 2 * (point.Y + 4 * margin));
            start = time;
            duration = Vector2.Distance(from, to) / 120;
            restart = time + duration + random.Next(5, 10);
        }

        internal void Draw(DrawingContext g, Image atlas, Rect view, Vector2 camera, double time)
        {
            if (time >= restart) Start(view, camera, time);
            double elapsed = time - start;
            if (elapsed >= duration) return;
            Vector2 at = Vector2.Lerp(from, to, (float)(elapsed / duration)) - camera;
            var source = new Rect(1 + (int)(elapsed * 6 % 3) * 65, 1, 63, 56);
            Transform2D matrix = Transform2D.Identity;
            matrix.M00 = to.X > from.X ? -scale : scale;
            matrix.M11 = scale;
            g.Color = new Color(50, 50, 50, 80);
            g.DrawImageMatrix(atlas, ref matrix, source, at.X, at.Y + 240);
            g.Color = Color.White;
            g.DrawImageMatrix(atlas, ref matrix, source, at.X, at.Y);
        }
    }

    internal void Draw(DrawingContext g, ManorContent content, Vector2 camera, Rect view, double time)
    {
        g.PushState();
        g.ColorizeImages = true;
        var atlas = content.Picture("Scenery_ambient_wildlife");
        foreach (var bird in birds) bird.Draw(g, atlas, view, camera, time);
        g.PopState();
    }
}
