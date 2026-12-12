using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Regions;

internal sealed partial class GoldenIslandView
{
    private const int GymReachAction = 3;
    internal const double GymRepetitionSeconds = 2;

    internal readonly record struct GymStance(double SourceTime, int Drop, bool Flip)
    {
        internal static GymStance At(double elapsed, bool flip)
        {
            double phase = elapsed % GymRepetitionSeconds;
            double bend = Math.Clamp(Math.Min(phase - .30, 1.70 - phase) / .55, 0, 1);
            bend *= bend * (3 - 2 * bend);
            // Island action 3 has tool-free neutral and reaching poses. Sample the centers of four keys.
            double sourceTick = bend switch { < .15 => 1.5, < .45 => 11.5, < .75 => 14, _ => 16 };
            bool alternate = (int)(elapsed / GymRepetitionSeconds) % 2 != 0;
            return new(sourceTick / 24, (int)Math.Round(11 * bend), flip ^ alternate);
        }
    }

    private sealed class WorkerVisit(PlacedDecor place, int slot, IslandTile entrance, Vector2 pose, float depth, int action,
        bool flipped, double duration)
    {
        internal readonly PlacedDecor Place = place;
        internal readonly int Slot = slot;
        internal readonly IslandTile Entrance = entrance;
        internal readonly Vector2 Pose = pose;
        internal readonly float Depth = depth;
        internal readonly int Action = action;
        internal readonly bool Flipped = flipped;
        internal readonly double Duration = duration;
        internal double Started = -1, Leaves = -1;
    }

    private sealed class LeisureWorker(IslandMapWalker walker, double nextVisit)
    {
        internal readonly IslandMapWalker Walker = walker;
        internal double NextVisit = nextVisit;
        internal WorkerVisit? Visit;
    }

    private readonly List<LeisureWorker> islandWorkers = [];
    internal IEnumerable<(int Id, int Slot, int Action)> IslandLeisureActivity => islandWorkers
        .Where(worker => worker.Visit is { Started: >= 0, Leaves: < 0 } visit &&
            animation >= visit.Started + VisitEntryTime(visit))
        .Select(worker => (worker.Visit!.Place.Id, worker.Visit.Slot, worker.Visit.Action));

    internal (Vector2 Anchor, double Elapsed, bool Flip)? IslandGymExercise
    {
        get
        {
            foreach (var worker in islandWorkers)
                if (worker.Visit is { Started: >= 0, Leaves: < 0 } visit && visit.Place.Id == GoldenIslandGame.IslandGymId &&
                    animation - visit.Started - VisitEntryTime(visit) is >= 0 and var elapsed)
                    return (visit.Pose - camera, elapsed, visit.Flipped);
            return null;
        }
    }

    private void UpdateIslandLeisure(double seconds)
    {
        int count = Math.Max(0, game.AvailableStaff);
        if (count < islandWorkers.Count) islandWorkers.RemoveRange(count, islandWorkers.Count - count);
        while (islandWorkers.Count < count)
        {
            var apartment = game.Buildings.First(item => item.Id == 30001);
            var start = game.NearestResidentTile(new IslandTile(apartment.X, apartment.Y).Center);
            var walker = new IslandMapWalker(start, unchecked(310_281 + islandWorkers.Count * 9_179));
            islandWorkers.Add(new(walker, animation + 1 + walker.Random.NextDouble() * 3));
        }
        foreach (var worker in islandWorkers)
        {
            if (UpdateLeisureVisit(worker, seconds)) continue;
            if (animation >= worker.NextVisit)
            {
                worker.NextVisit = animation + 5 + worker.Walker.Random.NextDouble() * 8;
                if (TryStartLeisureVisit(worker)) continue;
            }
            worker.Walker.Wander(game, seconds, 44.7f);
        }
    }

    private bool TryStartLeisureVisit(LeisureWorker worker, PlacedDecor? requested = null)
    {
        var random = worker.Walker.Random;
        int activity = random.Next(100);
        IEnumerable<PlacedDecor> candidates = requested is {} place ? [place] :
            game.State.Decor.Where(item => item.ConstructionReady == 0)
                .Where(item => item.Id == GoldenIslandGame.IslandGymId || (activity switch
                {
                    < 20 => false,
                    < 60 => game.Decor(item.Id).RestPlace is 1 or 10,
                    _ => game.Decor(item.Id).RestPlace == 8
                }))
                .OrderBy(_ => random.Next());
        foreach (var item in candidates)
        {
            var decor = game.Decor(item.Id);
            int seats = decor.RestPlace == 8 ? 3 : 1;
            if (seats == 0 || game.DecorApproach(item, worker.Walker.Position) is not {} entrance) continue;
            int slot = 0;
            while (slot < seats && islandWorkers.Any(other => other.Visit is {} visit && SameLeisureSite(visit.Place, item) &&
                visit.Slot == slot)) slot++;
            if (slot >= seats) continue;
            worker.Visit = PrepareLeisureVisit(item, decor, slot, entrance, random);
            worker.Walker.Go(game, entrance);
            return true;
        }
        return false;
    }

    private WorkerVisit PrepareLeisureVisit(PlacedDecor item, IslandDecor decor, int slot, IslandTile entrance, Random random)
    {
        var body = DecorImage(item.Id, item.Site, item.Flipped);
        Vector2 foot = item.Site.Center + new Vector2(0, 15);
        int width = item.Flipped ? decor.Width : decor.Height;
        int height = item.Flipped ? decor.Height : decor.Width;
        int along = width >= height ? Math.Max(1, width / 2) : height / 2;
        bool flip = width >= height;
        var pose = foot + new Vector2((flip ? 1 : -1) * along * 30, -along * 15);
        int action = 1;
        if (decor.RestPlace == 10)
        {
            action = 10;
            flip = width < height || width == height && !item.Flipped;
            pose += decor.Id switch
            {
                14226 => new(flip ? 23 : -23, -25),
                14221 => flip ? new(-30, -60) : new(-34, -55),
                _ => flip ? new(25, -20) : new(-25, -15)
            };
        }
        else if (decor.RestPlace == 8)
        {
            action = 9;
            pose = foot + (slot switch { 0 => new Vector2(-30, -90), 1 => new Vector2(30, -90), _ => new Vector2(0, -135) });
            flip = item.Flipped;
        }
        else if (decor.Id == GoldenIslandGame.IslandGymId)
        {
            action = GymReachAction;
            pose = foot + new Vector2(item.Flipped ? -27 : 27, -50);
            flip = item.Flipped;
        }
        else
            pose += flip ? width == 1 && height == 1 ? new(-25, 0) : new(-15, -7) : new(15, -7);
        double duration = decor.Id == GoldenIslandGame.IslandGymId ? GymRepetitionSeconds * random.Next(3, 6) :
            actor.DurationSeconds(action) * (action is 1 or 10 ? random.Next(60, 210) : random.Next(5, 11));
        return new(item, slot, entrance, pose, MathF.Max(body.Depth + .1f, pose.Y), action, flip, duration);
    }

    private bool UpdateLeisureVisit(LeisureWorker worker, double seconds)
    {
        if (worker.Visit is not {} visit) return false;
        if (!game.State.Decor.Any(item => item.ConstructionReady == 0 && SameLeisureSite(item, visit.Place)) ||
            !game.CanResidentWalk(visit.Entrance))
        {
            worker.Visit = null;
            worker.Walker.Reset(game);
            return false;
        }
        if (visit.Started < 0)
        {
            worker.Walker.Move(game, seconds, 44.7f);
            if (worker.Walker.Walking) return true;
            if (worker.Walker.Tile != visit.Entrance)
            {
                worker.Visit = null;
                return false;
            }
            visit.Started = animation;
        }
        if (visit.Leaves < 0 && animation >= visit.Started + VisitEntryTime(visit) + visit.Duration)
            visit.Leaves = animation;
        if (visit.Leaves < 0 || animation < visit.Leaves + VisitEntryTime(visit)) return true;
        worker.Visit = null;
        worker.NextVisit = animation + 5 + worker.Walker.Random.NextDouble() * 8;
        return false;
    }

    private static bool SameLeisureSite(PlacedDecor a, PlacedDecor b) =>
        a.Id == b.Id && a.Site == b.Site && a.Flipped == b.Flipped;

    private static double VisitEntryTime(WorkerVisit visit) => Vector2.Distance(visit.Pose, visit.Entrance.Center) / 60;

    private static float IslandWorkerDepth(LeisureWorker worker) => worker.Visit is { Started: >= 0 } visit ? visit.Depth : worker.Walker.Position.Y;

    private void DrawIslandWorker(DrawingContext g, LeisureWorker worker)
    {
        var walker = worker.Walker;
        var pos = walker.Position;
        int action = walker.BackFacing ? walker.Walking ? MoleActions.WalkBack : MoleActions.IdleBack :
            walker.Walking ? MoleActions.WalkFront : MoleActions.IdleFront;
        bool flip = walker.FacingLeft;
        double elapsed = animation;
        if (worker.Visit is { Started: >= 0 } visit)
        {
            double entryTime = VisitEntryTime(visit);
            double sinceEntry = animation - visit.Started;
            if (sinceEntry < entryTime || visit.Leaves >= 0)
            {
                bool leaving = visit.Leaves >= 0;
                float fraction = (float)((leaving ? animation - visit.Leaves : sinceEntry) / entryTime);
                pos = Vector2.Lerp(visit.Entrance.Center, visit.Pose, Math.Clamp(leaving ? 1 - fraction : fraction, 0, 1));
                action = (visit.Pose.Y < visit.Entrance.Center.Y) != leaving ? MoleActions.WalkBack : MoleActions.WalkFront;
                flip = (visit.Pose.X < visit.Entrance.Center.X) != leaving;
            }
            else
            {
                pos = visit.Pose;
                action = visit.Action;
                flip = visit.Flipped;
                elapsed = sinceEntry - entryTime;
                if (visit.Place.Id == GoldenIslandGame.IslandGymId)
                {
                    DrawGymExercise(g, pos - camera, GymStance.At(elapsed, flip));
                    return;
                }
            }
        }
        pos -= camera;
        actor.Draw(g, action, elapsed, pos.X, pos.Y, flipX: flip);
    }

    private void DrawGymExercise(DrawingContext g, Vector2 foot, GymStance stance)
    {
        if (stance.Drop == 0)
        {
            actor.Draw(g, GymReachAction, stance.SourceTime, foot.X, foot.Y, flipX: stance.Flip);
            return;
        }

        // Lower the torso intact. Compress the legs around the ground point to keep the feet in place.
        const int waistHeight = 22;
        foot.Y = MathF.Round(foot.Y);
        float legScale = (waistHeight - stance.Drop) / (float)waistHeight;
        var window = Viewport;
        int waist = Math.Clamp((int)foot.Y - waistHeight + stance.Drop, window.Y, window.Y + window.Height);
        g.PushState();
        g.ClipRect(new(window.X, window.Y, window.Width, waist - window.Y));
        actor.Draw(g, GymReachAction, stance.SourceTime, foot.X, foot.Y + stance.Drop, flipX: stance.Flip);
        g.PopState();

        g.PushState();
        g.ClipRect(new(window.X, waist, window.Width, window.Y + window.Height - waist));
        var bend = Transform2D.CreateScale(1, legScale);
        bend.M12 = foot.Y * (1 - legScale);
        g.PushTransform(bend);
        actor.Draw(g, GymReachAction, stance.SourceTime, foot.X, foot.Y, flipX: stance.Flip);
        g.PopTransform();
        g.PopState();
    }

    private bool InviteGymWorker(PlacedDecor gym)
    {
        var worker = islandWorkers.Where(worker => worker.Visit == null)
            .MinBy(worker => Vector2.DistanceSquared(worker.Walker.Position, gym.Site.Center));
        return worker != null && TryStartLeisureVisit(worker, gym);
    }
}

internal sealed partial class GoldenIslandGame
{
    internal void ReportGymStatus() => Status = "健身馆已开放，建筑施工所需时间减半。";
}
