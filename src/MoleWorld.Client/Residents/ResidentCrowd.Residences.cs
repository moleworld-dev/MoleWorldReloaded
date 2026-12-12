using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

internal sealed partial class ResidentCrowd
{
    private sealed class ResidenceVisit(ResidenceWork work, float frontX)
    {
        internal ResidenceWork Work = work;
        internal bool FaceRight = work.Target.X <= frontX;
        internal int Action;
    }

    private readonly Dictionary<int, Walker> residenceActors = [];
    private readonly List<Tile> pendingResidences = [];
    private readonly List<int> releasedBuilders = [];

    internal (int Key, Tile Site, int HouseId, int Action, Vector2 Position)[] ResidenceResidents =>
        residenceActors.Values.Select(worker =>
        {
            var visit = worker.Residence!;
            return (visit.Work.Key, visit.Work.Site, visit.Work.ObjectId, visit.Action, worker.Position);
        }).ToArray();

    internal (Tile House, Tile BornTile, Vector2 Position)? LastResidenceBirth { get; private set; }

    internal void UpdateResidenceWorkers(ManorScene scene, FarmGame game, DateTimeOffset time)
    {
        SetResidentScene(scene, game, clock);
        if (residenceActors.Count == 0 && game.ResidenceWorkers.Count == 0) return;
        long now = game.ResidencesPaused ? game.ResidenceClockMilliseconds : time.ToUnixTimeMilliseconds();
        releasedBuilders.Clear();
        foreach (var (key, worker) in residenceActors)
        {
            var work = worker.Residence!.Work;
            if (game.ResidenceWorkers.TryGetValue(work.Site, out var job) && job.Key == key ||
                game.ResidenceWorkers.Values.Any(other => other.Key == key)) continue;
            worker.Residence = null;
            ReturnFieldWorker(worker, scene, game);
            releasedBuilders.Add(key);
        }
        foreach (int key in releasedBuilders) residenceActors.Remove(key);

        if (!game.ResidencesPaused && game.AvailableResidentCount > 0)
        {
            pendingResidences.Clear();
            foreach (var (site, work) in game.ResidenceWorkers)
                if (work.CanCallWorker && work.Route.Count == 0 && now - work.OrderedAt >= 100) pendingResidences.Add(site);
            if (pendingResidences.Count > 0)
            {
                FillIdleResidents(scene, game, game.AvailableResidentCount);
                pendingResidences.Sort((a,b) => game.ResidenceWorkers[a].Key.CompareTo(game.ResidenceWorkers[b].Key));
            }
            foreach (var site in pendingResidences)
            {
                if (game.AvailableResidentCount == 0 || walkers.Count == 0) break;
                var builder = NearestResidentForField(scene, scene.BedFoot(site))!;
                if (!game.AssignResidenceWorker(site, WorkerTile(builder), time, builder.Position)) continue;
                ReleaseWanderer(builder);
                var work = game.ResidenceWorkers[site];
                builder.Residence = new(work, scene.BedFoot(site).X);
                residenceActors.Add(work.Key, builder);
            }
        }
        foreach (var work in game.ResidenceWorkers.Values)
        {
            if (work.Route.Count == 0) continue;
            if (!residenceActors.TryGetValue(work.Key, out var builder))
            {
                // On map load the construction clock is already running. The resident starts
                // at the building foot and takes the last step to the hammering position.
                builder = CreateResident(work.Route[0], 0);
                builder.Residence = new(work, scene.BedFoot(work.Site).X);
                residenceActors.Add(work.Key, builder);
            }
            var visit = builder.Residence!;
            if (work.Target != visit.Work.Target || work.Site != visit.Work.Site)
                visit.FaceRight = work.Target.X <= scene.BedFoot(work.Site).X;
            visit.Work = work;
            if (now < work.ArrivesAt || work.QuickWorksiteProgress.HasValue && work.StartedAt == long.MaxValue)
            {
                double age = Math.Max(0, now - work.DispatchedAt) / 1000d;
                visit.Action = ApproachField(scene, builder, work.Route, work.Target, work.Origin, age, timeFromFoot: true);
            }
            else
            {
                // initBulidPosData clamps both edges to one step. Drawing a new work point after
                // a hammering cycle returns the same point for every positive-size retail building.
                builder.From = builder.To = work.Route[^1];
                builder.Position = work.Target;
                builder.Flip = visit.FaceRight;
                builder.Clock = (now - work.ArrivesAt) / 1000d;
                visit.Action = MoleActions.Build;
            }
        }
    }

    private void DrawResidenceWorker(DrawingContext g, ASpriteSheet mole, Walker worker, Vector2 at)
    {
        int action = worker.Residence!.Action;
        mole.Draw(g, action, worker.Clock, at.X, at.Y, 1, worker.Flip);
        if (action != MoleActions.Build) DrawWorkerAlarm(g, at + new Vector2(20,-96), worker.Clock, true);
    }

    internal void DrawResidenceClock(DrawingContext g, Tile site, Vector2 basePoint, int parentHeight, DateTimeOffset time)
    {
        if (currentGame == null || !currentGame.ResidenceWorkers.TryGetValue(site, out var work) ||
            work.StartedAt != long.MaxValue) return;
        long now = currentGame.ResidencesPaused ? currentGame.ResidenceClockMilliseconds : time.ToUnixTimeMilliseconds();
        // quickBuild cancels the scheduled hire, but removes an already attached clock at its 0.5s callback.
        if (work.QuickWorksiteProgress.HasValue && !work.QuickKeepsResidentClock) return;
        double age = (now - work.OrderedAt - 100) / 1000d;
        if (age >= 0 && (now < work.ArrivesAt || work.QuickWorksiteProgress.HasValue))
            DrawPropertyWorkerAlarm(g, basePoint, parentHeight, age);
    }

    private void OnHouseResidentAdded(Tile site, int count)
    {
        if (currentGame == null || currentScene == null) return;
        for (int i = 0; i < count; i++)
        {
            Tile born = ResidenceBornTile(currentScene, currentGame);
            Walker walker = CreateBornResident(currentScene, born, random.NextDouble() * 2);
            walkers.Add(walker);
            LastResidenceBirth = (site, born, walker.Position);
        }
    }

    private Walker CreateBornResident(ManorScene scene, Tile born, double delay)
    {
        Walker walker = CreateResident(born, delay);
        walker.BornAt = born;
        walker.Position = scene.ActorFoot(born);
        return walker;
    }

    private Tile ResidenceBornTile(ManorScene scene, FarmGame game, Random? source = null)
    {
        source ??= random;
        // VillageLayer.setAreas stores eight authored iPad rectangles used by curBornArea.
        (int left, int width) = game.ResidentBornAreaKey switch
        {
            1 => (950, 950),
            3 => (-840, 2760),
            5 => (950, 1900),
            7 => (-840, 3860),
            13 => (950, 2890),
            15 => (-840, 4680),
            29 => (950, 3490),
            31 => (-840, 5280),
            _ => (950, 950)
        };
        int bottom = game.SouthExpanded ? 50 : 350;
        Tile candidate = SampleGround(scene, game, new(left, bottom, width, 950 - bottom), source);
        return NearestWalkableGround(game, candidate);
    }
}
