using WindEngine.Graphics.Drawing;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Scenery;

internal sealed partial class ManorScenery
{
    internal static bool IsLadybug(int id) => id is 14215 or 14501;

    private sealed class Ladybug(int id, bool mirrored, double created)
    {
        internal readonly int Id = id;
        internal readonly bool Mirrored = mirrored;
        internal double RestStarted = created;
        internal FlightTimes? Flight;
    }

    private readonly record struct FlightTimes(double Start, double AtEdge, double AtTop, double Landed)
    {
        internal double Depart => Start + .1;
        internal double Turned => AtEdge + .1;
        internal double Ends => Landed + 1;
    }

    private readonly Dictionary<Tile, Ladybug> placedLadybugs = [];
    private readonly Dictionary<int, Ladybug> snapshotLadybugs = [];

    private Ladybug PlacedLadybug(Tile site, int id, bool mirror, double time)
    {
        if (!placedLadybugs.TryGetValue(site, out var bug) || bug.Id != id || bug.Mirrored != mirror)
            placedLadybugs[site] = bug = new(id, mirror, time);
        return bug;
    }

    private static bool Fly(Ladybug bug, Rect body, double time)
    {
        if (bug.Flight is {} flight && time < flight.Ends) return false;
        // SpacialObject.playLadybugFlyAnimation uses these iPad speeds (pixels per second).
        double atEdge = time + .1 + new Vector2(body.Width * .5f, body.Height * .8f).Length() / 120;
        double atTop = atEdge + .1 + body.Width * .5 / 25;
        var times = new FlightTimes(time, atEdge, atTop, atTop + body.Height * .8 / 20);
        bug.Flight = times;
        bug.RestStarted = times.Ends;
        return true;
    }

    internal bool FlyPlacedLadybug(Tile site, int id, bool mirror, double time) =>
        content.Catalog.World(id) is {} art && Fly(PlacedLadybug(site, id, mirror, time), art.Source, time);

    internal (double Start, double Ends)? LadybugFlightAt(Tile site, double time) =>
        placedLadybugs.TryGetValue(site, out var bug) && bug.Flight is {} flight && time < flight.Ends ? (flight.Start, flight.Ends) : null;

    private Ladybug SnapshotLadybug(SceneSprite sprite, double time)
    {
        if (!snapshotLadybugs.TryGetValue(sprite.Index, out var bug))
            snapshotLadybugs[sprite.Index] = bug = new(sprite.ObjectId, sprite.Flip, time);
        return bug;
    }

    internal bool FlySnapshotLadybug(SceneSprite sprite, double time) => Fly(SnapshotLadybug(sprite, time), sprite.Bounds, time);

    internal void DrawSnapshotLadybug(DrawingContext g, SceneSprite sprite, Rect body, double time) =>
        DrawLadybug(g, SnapshotLadybug(sprite, time), body, time);

    internal void DrawPlacedLadybug(DrawingContext g, int id, bool mirror, Tile site, Rect body, double time, bool preview)
    {
        if (preview) DrawLadybugWing(g, content, id, 1, new(body.X + body.Width * .5f, body.Y + body.Height * .5f), mirror, 0);
        else DrawLadybug(g, PlacedLadybug(site, id, mirror, time), body, time);
    }

    internal static int LadybugFlapFrame(double seconds) => (int)(seconds * 24) % 3 == 1 ? 3 : 2;

    internal static int RestingLadybugFrame(double elapsed)
    {
        // Three repeats of 2,3,2 followed by four seconds on the original resting frame.
        double phase = Math.Max(0, elapsed) % 4.375;
        return phase < .375 ? LadybugFlapFrame(phase) : 1;
    }

    private void DrawLadybug(DrawingContext g, Ladybug bug, Rect body, double time)
    {
        Vector2 center = new(body.X + body.Width * .5f, body.Y + body.Height * .5f);
        if (bug.Flight is not {} flight || time >= flight.Ends)
        {
            DrawLadybugWing(g, content, bug.Id, RestingLadybugFrame(time - bug.RestStarted), center, bug.Mirrored, 0);
            return;
        }

        int frame = LadybugFlapFrame(time - flight.Start);
        float side = bug.Mirrored ? -1 : 1;
        Vector2 edge = new(side * body.Width * .4f, -body.Height * .4f);
        Vector2 top = new(0, -body.Height * .8f);
        float tilt = -40 * side, angle = 0;
        bool mirror = bug.Mirrored;
        float Progress(double start, double end) => (float)((time - start) / (end - start));
        if (time < flight.Depart) angle = tilt * Progress(flight.Start, flight.Depart);
        else if (time < flight.AtEdge)
        {
            angle = tilt;
            center += edge * Progress(flight.Depart, flight.AtEdge);
        }
        else if (time < flight.Turned)
        {
            angle = tilt * (1 - Progress(flight.AtEdge, flight.Turned));
            center += edge;
        }
        else if (time < flight.AtTop)
        {
            mirror = !mirror;
            center += Vector2.Lerp(edge, top, Progress(flight.Turned, flight.AtTop));
        }
        else if (time < flight.Landed)
        {
            mirror = !mirror;
            center += top * (1 - Progress(flight.AtTop, flight.Landed));
        }
        DrawLadybugWing(g, content, bug.Id, frame, center, mirror, angle);
    }

    internal static void DrawLadybugWing(DrawingContext g, ManorContent content, int id, int frame, Vector2 center, bool mirror, float clockwise)
    {
        if (content.Catalog.Variant(id, frame) is not {} wing) return;
        var transform = Transform2D.Identity;
        if (mirror) transform.Scale(-1, 1);
        if (clockwise != 0) transform.RotateDeg(-clockwise);
        g.DrawImageMatrix(content.Picture(wing.Id), ref transform, wing.Source, center.X, center.Y);
    }
}
