using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private const int TransformSmoke = -1;
    private sealed class CandyVisit(int key, int candyId, Tile site)
    {
        internal readonly int Key = key, CandyId = candyId;
        internal readonly Tile Site = site;
        internal CandyForm? Form;
        internal int Action;
        internal double Time;
        internal Vector2? StartingPosition;
        internal GroundCandy? Food;
        internal double? DispatchSeconds;
    }

    private sealed class GroundCandy(Tile site, int candyId, bool flipped) : Walker(site, 0)
    {
        internal readonly int CandyId = candyId;
        internal readonly bool Flipped = flipped;
        internal double? DispatchSeconds;
    }

    private readonly Dictionary<int, Walker> candyActors = [];
    private readonly HashSet<int> activeCandyKeys = [];
    private readonly List<int> releasedCandyKeys = [];
    private readonly List<GroundCandy> waitingGround = [];
    private long waitingGroundRevision = -1, searchedLayout = -1;
    private int lastWaitingKey, previousIdleCount;
    private double retryCandyAt, lastCandyRetry = double.NegativeInfinity;
    private Tile? searchedCandy;
    private IReadOnlySet<Tile>? reachableFromCandy;
    private ManorContent? candyContent;
    private ASpriteSheet? candySheet;

    internal (int Key, Tile Site, int CandyId, int Action, Vector2 Position)[] CandyResidents =>
        candyActors.Values.Select(w =>
        {
            var c = w.Candy!;
            return (c.Key, c.Site, c.CandyId, c.Action, w.Position);
        }).ToArray();

    internal bool DropCandy(FarmGame game, int id, Tile site, DateTimeOffset now, bool flipped = false)
    {
        if (currentGame != game || currentScene == null || !game.CanPlaceCandy(id, site))
            return false;
        if (game.AvailableResidentCount > 0 && NearestCandyWorker(game, site) is {} walker &&
            game.DropCandy(id, site, now, WorkerTile(walker), flipped))
        {
            ReserveCandyWorker(walker, site, game.CandyDrops[site]);
            return true;
        }
        return game.PlaceWaitingCandy(id, site, now, flipped);
    }

    private static Tile WorkerTile(Walker walker) => walker.Progress > .5 ? walker.To : walker.From;

    private Walker? NearestCandyWorker(FarmGame game, Tile site)
    {
        if (walkers.Count == 0) return null;
        if (searchedCandy != site || searchedLayout != game.LayoutRevision || reachableFromCandy == null)
        {
            // One reverse flood serves all the idle residents, even when the candy is isolated.
            reachableFromCandy = game.CandyReachableFloors(site);
            searchedCandy = site;
            searchedLayout = game.LayoutRevision;
        }
        Vector2 target = currentScene!.Center(site);
        return walkers.Where(w => reachableFromCandy.Contains(WorkerTile(w)))
            .MinBy(w => Math.Abs(w.Position.X - target.X) + Math.Abs(w.Position.Y - target.Y));
    }

    private void ReserveCandyWorker(Walker walker, Tile site, CandyDrop order)
    {
        ReleaseWanderer(walker);
        walker.Candy = new(order.Key, order.Id, site) { StartingPosition = walker.Position };
        candyActors.Add(order.Key, walker);
    }

    private void RetryWaitingCandy(FarmGame game, long now)
    {
        if (game.WaitingCandies.Count == 0) { previousIdleCount = 0; return; }
        int available = Math.Min(walkers.Count, game.AvailableResidentCount);
        if (available == 0) { previousIdleCount = 0; return; }
        if (clock - lastCandyRetry < .2 ||
            clock < retryCandyAt && searchedLayout == game.LayoutRevision && available <= previousIdleCount) return;
        lastCandyRetry = clock;
        previousIdleCount = available;
        // Rotate attempts across piles so a permanently cut-off candy cannot hold up others.
        var waiting = game.WaitingCandies.MinBy(p => (p.Value.Key <= lastWaitingKey, p.Value.Key));
        lastWaitingKey = waiting.Value.Key;
        retryCandyAt = clock + 1;
        if (NearestCandyWorker(game, waiting.Key) is not {} walker ||
            !game.AssignWaitingCandy(waiting.Key, WorkerTile(walker), DateTimeOffset.FromUnixTimeMilliseconds(now))) return;
        ReserveCandyWorker(walker, waiting.Key, game.CandyDrops[waiting.Key]);
        retryCandyAt = clock + .2;
    }

    private void ClearCandyResidents()
    {
        candyActors.Clear();
        waitingGround.Clear();
        waitingGroundRevision = searchedLayout = -1;
        reachableFromCandy = null;
        searchedCandy = null;
        lastWaitingKey = previousIdleCount = 0;
        retryCandyAt = 0;
        lastCandyRetry = double.NegativeInfinity;
    }

    private void UpdateCandyResidents(ManorScene scene, FarmGame game, long now, ManorContent content, double dt)
    {
        candyContent = content;
        RetryWaitingCandy(game, now);
        if (waitingGroundRevision != game.LayoutRevision || waitingGround.Count != game.WaitingCandies.Count)
        {
            waitingGround.Clear();
            foreach (var (site, candy) in game.WaitingCandies)
                waitingGround.Add(new(site, candy.Id, candy.Flipped) { Position = scene.Center(site) });
            waitingGroundRevision = game.LayoutRevision;
        }
        activeCandyKeys.Clear();
        foreach (var (site, order) in game.CandyJourneys)
        {
            var walker = GetCandyWalker(order.Key, order.Id, site, order.Route[0]);
            UpdateCandyJourney(scene, walker, order, now);
            var visit = walker.Candy!;
            if (now < order.StartsEatingAt)
            {
                visit.Food ??= new GroundCandy(site, visit.CandyId, order.Flipped) { Position = scene.Center(site) };
                visit.Food.DispatchSeconds = visit.DispatchSeconds;
            }
            else visit.Food = null;
        }
        // A walking form writes back its last completed tile. Indexing keeps the list valid for its siblings.
        for (int i = 0; i < game.CandyForms.Count; i++)
        {
            var form = game.CandyForms[i];
            int candyId = form.Id switch { 1301 => 1201, 1302 => 1203, 1303 => 1207, 1304 => 1208, _ => 0 };
            var walker = GetCandyWalker(form.Key, candyId, form.Site, form.Position);
            var candy = walker.Candy!;
            if (candy.Form == null)
            {
                walker.From = walker.To = form.Position;
                walker.WanderRoute.Clear();
                walker.LastWanderEdge = -1;
                walker.Progress = walker.Pause = walker.Clock = 0;
                walker.Flip = walker.Back = false;
            }
            candy.Form = form;
            candy.Food = null;
            candy.DispatchSeconds = null;
            if (now >= form.EndsAt)
            {
                candy.Action = TransformSmoke;
                candy.Time = (now - form.EndsAt) / 1000d;
            }
            else
            {
                candy.Action = form.Id;
                if (form.Id is 1301 or 1303)
                {
                    Tile previous = walker.From;
                    WalkToMapEdge(scene, game, walker, dt, ResidentWalkSpeed, keepPosition: true);
                    if (previous != walker.From) game.UpdateCandyFormPosition(form.Key, walker.From);
                }
                candy.Time = walker.Clock;
            }
            walker.Position = Vector2.Lerp(scene.Center(walker.From), scene.Center(walker.To), (float)walker.Progress);
        }
        if (activeCandyKeys.Count == candyActors.Count) return;
        releasedCandyKeys.Clear();
        foreach (var (key, actor) in candyActors)
        {
            if (activeCandyKeys.Contains(key)) continue;
            actor.Candy = null;
            actor.WanderRoute.Clear();
            actor.To = actor.From;
            actor.Progress = actor.Steps = 0;
            actor.Pause = .5;
            walkers.Add(actor);
            releasedCandyKeys.Add(key);
        }
        foreach (int key in releasedCandyKeys) candyActors.Remove(key);
    }

    private Walker GetCandyWalker(int key, int candyId, Tile site, Tile start)
    {
        activeCandyKeys.Add(key);
        if (candyActors.TryGetValue(key, out var walker)) return walker;
        walker = CreateResident(start, 0);
        walker.Candy = new(key, candyId, site);
        candyActors.Add(key, walker);
        return walker;
    }

    private static void UpdateCandyJourney(ManorScene scene, Walker walker, CandyDrop order, long now)
    {
        var visit = walker.Candy!;
        var route = order.Route;
        long calledAt = order.CalledAt;
        visit.DispatchSeconds = now >= calledAt && now < order.StartsEatingAt ? (now - calledAt) / 1000d : null;
        if (now < calledAt)
        {
            walker.From = walker.To = route[0];
            walker.Position = visit.StartingPosition ?? scene.Center(walker.From);
            walker.Progress = 0;
            visit.Action = walker.Back ? MoleActions.IdleBack : MoleActions.IdleFront;
            visit.Time = 0;
            return;
        }
        if (route.Count > 1 && now < order.StartsEatingAt)
        {
            double progress = Math.Clamp((double)(now - calledAt) /
                Math.Max(1, order.StartsEatingAt - calledAt), 0, 1) * (route.Count - 1);
            int step = Math.Min((int)progress, route.Count - 2);
            walker.From = route[step];
            walker.To = route[step + 1];
            Vector2 from = step == 0 && visit.StartingPosition is {} start ? start : scene.Center(walker.From);
            Vector2 to = scene.Center(walker.To);
            Face(walker, to - from);
            walker.Progress = progress - step;
            walker.Position = Vector2.Lerp(from, to, (float)walker.Progress);
            visit.Action = walker.Back ? MoleActions.WalkBack : MoleActions.WalkFront;
            visit.Time = (now - calledAt) / 1000d;
            return;
        }
        walker.From = walker.To = route[^1];
        walker.Position = scene.Center(walker.From);
        walker.Progress = 0;
        Face(walker, scene.Center(visit.Site) - walker.Position);
        if (now < order.EatsAt)
        {
            visit.Action = 8;
            visit.Time = Math.Max(0, now - order.StartsEatingAt) / 1000d;
        }
        else
        {
            visit.Action = FarmGame.CandyExpressionAction(order.Id);
            visit.Time = (now - order.EatsAt) / 1000d;
        }
    }

    private ASpriteSheet CandySheet()
    {
        if (candySheet != null) return candySheet;
        using var metadata = new MemoryStream(candyContent!.Data("CandyResidentMotion"), false);
        return candySheet = ASpriteSheet.Load(metadata, candyContent.Picture("CandyResidentSheet"));
    }

    private static int AnimalClip(int id, Walker walker) => id == 1301 ? 0 : walker.Back ? 3 : 2;

    private void DrawCandyResident(DrawingContext g, ASpriteSheet mole, Walker walker, Vector2 at)
    {
        var candy = walker.Candy!;
        int id = candy.Action;
        if (id == TransformSmoke)
            CandySheet().Draw(g, 1, candy.Time, at.X, at.Y, loop: false);
        else if (id is 1301 or 1303)
            CandySheet().Draw(g, AnimalClip(id, walker), candy.Time, at.X, at.Y, 1, walker.Flip);
        else if (id is 1302 or 1304)
        {
            if (candyContent!.Catalog.World(id) is {} art)
                g.DrawImageMirror(candyContent.Picture(art.Id), new Rect((int)MathF.Round(at.X - art.Source.Width * .5f),
                    (int)MathF.Round(at.Y - art.Source.Height), art.Source.Width, art.Source.Height), art.Source,
                    candy.Form?.Flipped == true);
        }
        else
            mole.Draw(g, id, candy.Time, at.X, at.Y, 1, walker.Flip, loop: id != 8);
        if (candy.DispatchSeconds is {} age)
            DrawWorkerAlarm(g, at + new Vector2(20, -96), age, true);
    }

    private void DrawGroundCandy(DrawingContext g, GroundCandy food, Vector2 at)
    {
        if (candyContent!.Catalog.World(food.CandyId) is not {} art) return;
        int width = art.Source.Width, height = art.Source.Height;
        g.DrawImageMirror(candyContent.Picture(art.Id),
            new Rect((int)MathF.Round(at.X - width * .5f), (int)MathF.Round(at.Y - height), width, height), art.Source, food.Flipped);
        if (food.DispatchSeconds is {} age) DrawWorkerAlarm(g, at - new Vector2(0, height), age, false);
    }

    private void DrawWorkerAlarm(DrawingContext g, Vector2 bottom, double age, bool onResident)
    {
        float scale = onResident ? .8f : 1f;
        double period = onResident ? .4 : .5;
        if (onResident)
        {
            double step = age / period % 2;
            bottom.Y -= (float)(3 * (step <= 1 ? step : 2 - step));
        }
        DrawWorkerAlarmAt(g, bottom, age, scale, period);
    }

    private void DrawWorkerAlarmAt(DrawingContext g, Vector2 bottom, double age, float scale, double period)
    {
        var face = candyContent!.Picture("WorkerAlarmFace");
        var hand = candyContent.Picture("WorkerAlarmHand");
        Vector2 center = bottom - new Vector2(0, face.Height * scale * .5f);
        var matrix = Transform2D.Identity;
        matrix.Scale(scale, scale);
        g.DrawImageMatrix(face, ref matrix, new(0, 0, face.Width, face.Height), center.X, center.Y);
        matrix.RotateRad((float)(-Math.Tau * (age % period) / period));
        g.DrawImageMatrix(hand, ref matrix, new(0, 0, hand.Width, hand.Height), center.X, center.Y);
    }

    internal CandyForm? PickCandyTransform(Vector2 world)
    {
        for (int i = ordered.Count - 1; i >= 0; i--)
        {
            Walker walker = ordered[i];
            if (walker.Candy is not { Form: {} form, Action: >= 1301 and <= 1304 } visit) continue;
            Vector2 delta = world - walker.Position;
            if (form.Id is 1301 or 1303)
            {
                // TransAnimal.checkAreaTouched uses the current animation frame and twice its height.
                var (width, height) = CandySheet().FrameSize(AnimalClip(form.Id, walker), visit.Time);
                if (Math.Abs(delta.X) <= width / 2f && delta.Y >= -1.5f * height && delta.Y <= height * .5f)
                    return form;
            }
            else if (candyContent!.Catalog.World(form.Id) is {} art && Math.Abs(delta.X) <= art.Source.Width / 2f &&
                delta.Y >= -art.Source.Height && delta.Y <= 0)
                return form;
        }
        return null;
    }
}
