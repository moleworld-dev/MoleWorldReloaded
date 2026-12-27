using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Animation;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Residents;

// Economic state lives in FarmGame. Walking positions are transient, like the source actor manager.
internal sealed partial class ResidentCrowd
{
    private class Walker(Tile tile, double delay)
    {
        internal Tile From = tile, To = tile;
        internal Vector2 Position;
        internal double Pause = delay, Progress, Clock;
        internal int Steps;
        internal bool Back, Flip;
        internal NpcPrompt? Prompt;
        internal RestVisit? Visit;
        internal CandyVisit? Candy;
        internal FieldVisit? Field;
        internal TillingVisit? Tilling;
        internal ResidenceVisit? Residence;
        internal Tile? BornAt;
        internal Stack<Tile> WanderRoute = [];
        internal int LastWanderEdge = -1;
        internal Vector2? ReturnFromField;
        internal float Depth;
        internal int ResidentId;
        internal int HelloAction;
        internal double HelloStarted, HelloEnds;
    }

    private readonly Random random = new(550);
    private readonly List<Walker> walkers = [];
    private readonly List<Walker> ordered = [];
    private FarmGame? currentGame;
    private ManorScene? currentScene;
    private int drawIndex;
    private int nextResidentId;
    private double clock;

    internal (int Id, Tile? BornAt, Vector2 Position)[] IdleResidentActors =>
        walkers.Select(walker => (walker.ResidentId, walker.BornAt, walker.Position)).ToArray();

    private void SetResidentScene(ManorScene scene, FarmGame game, double elapsed)
    {
        if (currentGame != game)
        {
            if (currentGame != null)
            {
                currentGame.HouseResidentAdded -= OnHouseResidentAdded;
                currentGame.QuestWorkersChanged -= OnQuestWorkersChanged;
                ClearYaliFoodWorkers(currentGame);
            }
            walkers.Clear();
            ballFlights.Clear();
            springCurtains.Clear();
            currentGame = game;
            game.HouseResidentAdded += OnHouseResidentAdded;
            game.QuestWorkersChanged += OnQuestWorkersChanged;
            nextResidentId = 0;
            residenceActors.Clear();
            LastResidenceBirth = null;
            princess = null;
            mason = null;
            oscar = null;
            puti = null;
            lele = null;
            yali = null;
            yaliGreetingEnd = 0;
            lelePresenting = false;
            leleGiftOpen = false;
            leleGreetingEnd = 0;
            greetingUntil = 0;
            beneficiaries.Clear();
            pets.Clear();
            ClearCandyResidents();
            ClearFieldResidents();
            tillingActors.Clear();
            clock = elapsed;
        }
        currentScene = scene;
    }

    internal void UpdateVisible(ManorScene scene, FarmGame game, double elapsed, DateTimeOffset time, ManorContent content,
        BedView[] sites, ASpriteSheet actor, Tile? movingFurniture, bool showMasonPrompt, bool showHomeNpcs,
        bool dispatchFood, Action<int> foodSound, Action<Vector2, int> foodReward, bool showOscarPrompt = false)
    {
        SetResidentScene(scene, game, elapsed);
        double dt = Math.Clamp(elapsed - clock, 0, .25);
        clock = elapsed;
        canPickUpBall = dispatchFood;
        ballSound = foodSound;
        UpdateBallFlights();
        previewFurniture = movingFurniture;
        RefreshFurniture(game, sites);
        UpdateTilling(scene, game, time);
        UpdateResidenceWorkers(scene, game, time);
        UpdateFieldResidents(scene, game, time, actor);
        UpdateCandyResidents(scene, game, time.ToUnixTimeMilliseconds(), content, dt);
        int count = game.AvailableResidentCount;
        if (walkers.Count > count) walkers.RemoveRange(count, walkers.Count - count);
        FillIdleResidents(scene, game, count);
        UpdateYaliFood(scene, game, actor, sites, elapsed, dt, dispatchFood, foodSound, foodReward, content);
        foreach (Walker walker in walkers)
        {
            if (walker.Visit is {} visit && !CanContinueRest(walker, visit, game))
            {
                walker.Visit = null;
                walker.HelloEnds = 0;
                walker.Pause = .5;
            }
            if (clock < walker.HelloEnds) continue;
            double walkingTime = Math.Min(dt, clock - walker.HelloEnds);
            if (walker.ReturnFromField != null && WalkOffField(walker, scene, game, walkingTime)) continue;
            if (walker.Visit != null && UpdateRest(walker, scene, game, actor, walkingTime)) continue;
            WalkToMapEdge(scene, game, walker, walkingTime, ResidentWalkSpeed, canRest: true);
            if (walker.BornAt != walker.From) walker.BornAt = null;
            walker.Position = Vector2.Lerp(scene.ActorFoot(walker.From), scene.ActorFoot(walker.To), (float)walker.Progress);
        }
        ordered.Clear();
        ordered.AddRange(walkers);
        ordered.AddRange(fieldActors.Values);
        ordered.AddRange(tillingActors.Values);
        ordered.AddRange(residenceActors.Values);
        ordered.AddRange(foodVisits.Values.Select(visit => visit.Worker));
        ordered.AddRange(waitingGround);
        foreach (var actorAtCandy in candyActors.Values)
        {
            ordered.Add(actorAtCandy);
            if (actorAtCandy.Candy?.Food is {} food) ordered.Add(food);
        }
        if (game.PrincessInManor) UpdatePrincess(scene, game, dt, time, content, showHomeNpcs);
        mason = UpdateMerchant(mason, 2, masonRandom, scene, game, dt, content, showMasonPrompt);
        if (showHomeNpcs)
        {
            oscar = UpdateMerchant(oscar, 5, oscarRandom, scene, game, dt, content, showOscarPrompt);
            UpdatePuti(scene, game, dt, content);
            if (game.IsQuestCompleted(8)) UpdateLele(scene, game, dt, time, content);
        }
        UpdateYali(scene, game, dt, time, content);
        AddPets(scene, game, dt, time, content);
        foreach (var walker in ordered)
            walker.Depth = ResidentDepth(scene, walker);
        ordered.Sort(static (a, b) => a.Depth.CompareTo(b.Depth));
    }

    internal void BeginDraw() => drawIndex = 0;

    private static float ResidentDepth(ManorScene scene, Walker walker)
    {
        if (walker.Visit is { Phase: RestPhase.Resting } rest) return rest.Depth;
        if (walker is GroundCandy || walker.Candy?.Form is { Mobile: false }) return walker.Position.Y;
        if (walker.From != walker.To)
            return scene.CrossingWalkDepth(walker.From, walker.To, walker.Position.Y);
        // Assigned residents can stand on a work point offset from their last routing tile.
        var standing = scene.Pick(walker.Position);
        return scene.CrossingWalkDepth(standing, standing, walker.Position.Y);
    }

    private void FillIdleResidents(ManorScene scene, FarmGame game, int count)
    {
        while (walkers.Count < count)
        {
            Tile at = ResidenceBornTile(scene, game);
            Walker walker = CreateBornResident(scene, at, random.NextDouble() * 2);
            walker.Clock = random.NextDouble() * 5;
            walkers.Add(walker);
        }
    }

    private Walker CreateResident(Tile tile, double delay) => new(tile, delay) { ResidentId = ++nextResidentId };

    private void OnQuestWorkersChanged(int count)
    {
        // releaseMoleForTask removes the first eligible actor in creation order, including resting actors.
        for (int i = 0; i < -count && walkers.Count > 0; i++)
            walkers.Remove(walkers.MinBy(static walker => walker.ResidentId)!);

        if (currentScene == null || currentGame == null) return;
        for (int i = 0; i < count; i++)
        {
            // addMoleForTask uses GenerateBornPos and immediately starts WanderTask on a new actor.
            Tile born = ResidenceBornTile(currentScene, currentGame);
            Walker walker = CreateBornResident(currentScene, born, 0);
            walkers.Add(walker);
        }
    }

    private static Tile NearestWalkableGround(FarmGame game, Tile origin)
    {
        if (!game.IsWalkBlocked(origin)) return origin;
        Tile nearest = origin;
        long distance = long.MaxValue;
        for (int y = 0; y < game.Map.Height; y++)
        for (int x = 0; x < game.Map.Width; x++)
        {
            long dx = (long)x - origin.X;
            long dy = 2L * (y - (long)origin.Y) - (x & 1) + (origin.X & 1);
            long candidate = dx * dx + dy * dy;
            Tile tile = new(x, y);
            if (candidate >= distance || game.IsWalkBlocked(tile)) continue;
            distance = candidate;
            nearest = tile;
        }
        return nearest;
    }

    private void UpdateNpcWalk(Walker actor, ManorScene scene, FarmGame game, double dt, Random source, bool greeting)
    {
        if (!greeting)
        {
            bool wasWalking = actor.From != actor.To;
            var facing = (actor.Flip, actor.Back);
            WalkToMapEdge(scene, game, actor, dt, ResidentWalkSpeed, source: source);
            if (actor.From != actor.To && (!wasWalking || facing != (actor.Flip, actor.Back))) actor.Clock = 0;
        }
        actor.Position = Vector2.Lerp(scene.ActorFoot(actor.From), scene.ActorFoot(actor.To), (float)actor.Progress);
    }

    internal void DrawThrough(DrawingContext g, ASpriteSheet sprite, Vector2 camera, Rect mapBounds, float depth)
    {
        while (drawIndex < ordered.Count && ordered[drawIndex].Depth <= depth)
        {
            Walker walker = ordered[drawIndex++];
            Vector2 at = walker.Position - camera;
            NpcPose? npc = walker switch
            {
                Merchant merchant => MerchantPose(merchant),
                _ when walker == princess => PrincessPose,
                _ when walker == puti => PutiPose,
                _ when walker == lele => LelePose,
                _ when walker == yali => YaliPose,
                _ => null
            };
            if (npc is {} poseWithPrompt)
            {
                DrawNpc(g, at, poseWithPrompt, walker.Prompt, mapBounds);
                continue;
            }
            if (at.X < mapBounds.X - 80 || at.X > mapBounds.X + mapBounds.Width + 80 ||
                at.Y < mapBounds.Y - 15 || at.Y > mapBounds.Y + mapBounds.Height + 87) continue;
            if (walker is PetWalker pet) { DrawPet(g, pet, at); continue; }
            if (walker is GroundCandy food) { DrawGroundCandy(g, food, at); continue; }
            if (!ShowResidentActors) continue;
            if (walker.Candy != null) { DrawCandyResident(g, sprite, walker, at); continue; }
            if (walker.Field != null) { DrawFieldResident(g, sprite, walker, at); continue; }
            if (walker.Tilling != null) { DrawTillingResident(g, sprite, walker, at); continue; }
            if (walker.Residence != null) { DrawResidenceWorker(g, sprite, walker, at); continue; }
            if (DrawYaliFoodWorker(g, sprite, walker, at)) continue;
            var pose = ResidentPose(walker);
            bool fading = walker.Visit is { Phase: RestPhase.Changing } && clock >= walker.HelloEnds;
            if (fading)
            {
                int alpha = (int)(255 * Math.Clamp(1 - walker.Visit!.Time / .5, 0, 1));
                if (alpha == 0) continue;
                g.PushState();
                g.ColorizeImages = true;
                g.Color = new Color(255, 255, 255, alpha);
            }
            sprite.Draw(g, pose.Action, pose.Elapsed, at.X, at.Y, flipX: pose.Flip, loop: pose.Loop);
            if (fading) g.PopState();
        }
    }

    private (int Action, double Elapsed, bool Flip, bool Loop) ResidentPose(Walker walker)
    {
        if (clock < walker.HelloEnds)
            return (walker.HelloAction, clock - walker.HelloStarted, true, false);
        bool walking = walker.From != walker.To || walker.ReturnFromField != null || walker.Visit?.Moving == true ||
            walker.Visit?.Phase == RestPhase.Changing;
        int action = walker.Visit?.Action ?? (walking
            ? (walker.Back ? MoleActions.WalkBack : MoleActions.WalkFront)
            : (walker.Back ? MoleActions.IdleBack : MoleActions.IdleFront));
        return (action, walker.Clock, walker.Flip, walker.Visit?.Phase != RestPhase.Playing);
    }

    internal void GreetResidents(Vector2 world, ASpriteSheet sprite, Action<int> playSound)
    {
        if (!ShowResidentActors) return;
        foreach (var walker in walkers)
        {
            // On arrival at the furniture WanderTask hands off to RestTask (type 3).
            if (clock < walker.HelloEnds || walker.Visit is { CanGreet: false }) continue;
            var pose = ResidentPose(walker);
            var bounds = sprite.FrameBounds(pose.Action, pose.Elapsed, pose.Flip);
            if (!NpcPose.HitAtSpritePosition(bounds, walker.Position, world)) continue;
            walker.HelloAction = Random.Shared.Next(2) == 0 ? 3 : 21;
            walker.HelloStarted = clock;
            walker.HelloEnds = clock + sprite.DurationSeconds(walker.HelloAction);
            int sound = Random.Shared.Next(100) switch
            {
                < 50 => Random.Shared.Next(5, 9),
                < 85 => Random.Shared.Next(191, 193),
                < 97 => 194,
                _ => 208
            };
            playSound(sound);
        }
    }

    private bool ReleaseWanderer(Walker walker)
    {
        if (!walkers.Remove(walker)) return false;
        walker.HelloEnds = 0;
        walker.Visit = null;
        walker.ReturnFromField = null;
        return true;
    }

    internal bool ShowResidentActors { get; set; } = true;
}
