using WindEngine.Input;
using WindEngine.Audio.Playback;
using MoleWorld.Client;
using MoleWorld.Client.Fishing;
using MoleWorld.Client.Scenery;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool FishingSession { get; init; }
    internal override int? FishingRoundSeed => FishingSession ? 12341 : null;

    private IEnumerable<bool> VerifyFishing()
    {
        var origin = new Vector2(512, 384);
        var sparks = StarBurst.Create(new Random(71), origin, 7, .1f);
        Require(sparks.Length == 20 && sparks.All(spark => spark.Count == 1 && spark.GetParticle(0).Position == origin),
            "the burst starts twenty atlas sprites at the hook");
        foreach (var spark in sparks) spark.Update(.05f);
        var firstRay = sparks[0].GetParticle(0);
        Require(Math.Abs(firstRay.Position.X - origin.X) < 1 && firstRay.Position.Y < origin.Y - 5 &&
            firstRay.Size > .1f && firstRay.Color.W < 1, "the first ray moves up as it grows and fades");
        foreach (var spark in sparks) spark.Update(.6f);
        Require(sparks.All(spark => spark.IsFinished), "one-shot rays expire without emitting another burst");

        void Pad(InputGamePadButtons buttons)
        {
            ArcadePad!.Set(buttons);
            Input.Poll(TimeSpan.Zero);
            Require(Input.Gamepads[0].Buttons == buttons, "The input source delivered the requested controller state.");
            base.OnUpdate(TimeSpan.Zero);
            ArcadePad.Set(0);
            Input.Poll(TimeSpan.Zero);
            base.OnUpdate(TimeSpan.Zero);
        }
        var lake = new Tile(94, 9);
        using var content = new ManorContent(Resources);
        VerifyFishingHook(content);
        var home = ManorScene.Load(content.Data("Manor_home"));
        var fixture = FarmGame.CreateEstate(home.Map, CurrentTime, [new(lake, 6008, 0, 0, 0)]);
        Require(fixture.BeginFishing() && fixture.CompleteFishing(1, 13000), "Restore a mature lake fixture.");
        Storage!.UserData.Write("manor/home.bin", fixture.Save());
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        int fishBefore = Game.TotalFish, xpBefore = Game.Experience;
        Tap(ToScreen(lake));
        yield return true;
        if (ActiveFishing == null)
        {
            Capture("fishing-building");
            Tap(new(854,657));
            yield return true;
        }
        var first = ActiveFishing ?? throw new InvalidOperationException("Expected the fishing pond.");
        using var music = Resources.Get<MusicTrack>(new("mole", "FishingMusic")).Load();
        Require(music.Value.IsPlaying, "the fishing theme starts on the trophy and instruction page");
        List<FishingSound> cues = [];
        first.Sound += cues.Add;
        Require(!first.Practice, "An available built lake starts a reward game.");
        var help = Capture("fishing-instructions");
        Pad(InputGamePadButtons.DPadDown); yield return true;
        var trophyPixels = Capture("fishing-pad-trophy");
        Require(!trophyPixels.SequenceEqual(help), "D-pad down must select the first trophy.");
        Pad(InputGamePadButtons.DPadUp); yield return true;
        var helpAgain = Capture("fishing-pad-instructions");
        Require(helpAgain.SequenceEqual(help), "D-pad up must restore the initial instruction artwork.");
        Tap(new(895, 483));
        yield return true;
        Capture("fishing-trophy-4");
        Tap(new(902,629));
        yield return true;
        Capture("fishing-water");
        Tap(new(38,38));
        yield return true;
        Require(first.IsPaused,"The 55-pixel pause control should open the pause window.");
        Capture("fishing-pause");
        Pad(InputGamePadButtons.DPadRight); yield return true;
        var exitFocus = Capture("fishing-pad-exit-focus");
        Pad(InputGamePadButtons.DPadLeft); yield return true;
        var continueFocus = Capture("fishing-pad-continue-focus");
        Require(!continueFocus.SequenceEqual(exitFocus), "The native selected-button scale follows the D-pad.");
        Pad(InputGamePadButtons.A);
        Require(!first.IsPaused,"Continue should restore the active pond.");
        var ordinary = first.Swimmers.Take(9).ToArray();
        Require(ordinary.All(fish => fish.IsOrdinary && !fish.Swimming && fish.Position.X is < 0 or > 1024),
            "Ordinary fish are initially idle beyond the pond edges.");
        base.OnUpdate(TimeSpan.FromSeconds(.9));
        base.OnUpdate(TimeSpan.FromSeconds(.9));
        Require(!ordinary.Any(fish => fish.Swimming), "The first ordinary fish waits on the two-second scheduler.");
        base.OnUpdate(TimeSpan.FromSeconds(.3));
        Require(ordinary.Count(fish => fish.Swimming) == 1, "The first scheduled tick starts one of nine ordinary fish.");
        var startingPose = ordinary.Select(fish => (Fish: fish, fish.Position, fish.Direction)).ToArray();
        var hazards = first.Swimmers.Where(fish => fish.Kind >= 8).ToArray();
        while (first.Elapsed < 13.35) base.OnUpdate(TimeSpan.FromSeconds(.1));
        Require(hazards.Length == 6 && hazards.All(fish => !fish.Swimming && fish.Position.X is < 0 or > 1024),
            "four crabs and two lobsters wait offscreen through the first eight dispatch ticks");
        base.OnUpdate(TimeSpan.FromSeconds(.21));
        var firstHazard = hazards.Single(fish => fish.Swimming);
        Require(firstHazard.PositionAt(1).Y != firstHazard.Position.Y, "the ninth tick sends one hazard across depths");
        bool sawDepthChange = false, sawTurn = false;
        for (int second = 0; second < 180 && !(sawDepthChange && sawTurn); second++)
        {
            base.OnUpdate(TimeSpan.FromSeconds(1));
            sawDepthChange |= startingPose.Any(sample => sample.Fish.Position.Y != sample.Position.Y);
            sawTurn |= startingPose.Any(sample => sample.Fish.Direction == -sample.Direction);
        }
        Require(sawDepthChange && sawTurn, "A live ordinary fish crosses depths and an unhooked fish turns after swimming.");
        Tap(new(480,625));
        base.OnUpdate(TimeSpan.FromSeconds(.7));
        yield return true;
        Capture("fishing-line");
        Tap(new(38,38)); yield return true;
        Require(first.IsPaused, "Pause reopened after casting.");
        Pad(InputGamePadButtons.DPadRight); Pad(InputGamePadButtons.A); yield return true;
        base.OnUpdate(TimeSpan.FromSeconds(.02));
        Require(InManor && !Game.FishingPending && !first.FinishedRound && first.RewardXp == 0,
            $"Leaving through pause: manor={InManor}, pending={Game.FishingPending}, closed={first.IsClosed}, paused={first.IsPaused}, result={first.FinishedRound}, XP={first.RewardXp}.");

        Key((KeyCode)'F');
        yield return true;
        var pond = ActiveFishing ?? throw new InvalidOperationException("Expected a second pond.");
        pond.Sound += cues.Add;
        int starsBeforeRound = cues.Count(cue => cue == FishingSound.CatchStars);
        Tap(new(902,629));
        Require(!pond.Practice, "Abandoning the prior round must leave the lake ready.");
        double nextCast = 0;
        bool seenRare = false;
        double warningStarted = 0;
        bool rareStarted = false;
        bool sawCatchStars = false;
        bool sawHookedFish = false;
        var expressions = new HashSet<string>();
        for (int tick = 0; tick < 12000 && !pond.IsResult; tick++)
        {
            if (pond.Weight >= 60 && !seenRare)
            {
                seenRare = true;
                warningStarted = pond.Elapsed;
                Require(!pond.Swimmers.Single(fish => fish.Kind is >= 3 and <= 6).Swimming, "the rare fish waits for the banner");
                yield return true;
                Capture("fishing-gold-run");
            }
            if (seenRare && !rareStarted && pond.Swimmers.Any(fish => fish.Kind is >= 3 and <= 6 && fish.Swimming))
            {
                rareStarted = true;
                Require(Math.Abs((pond.Elapsed - warningStarted) - 1024d / 60) < .2, "the rare fish follows the banner across the lake");
            }
            if (pond.CanCast || pond.Elapsed >= nextCast)
            {
                if (ChooseVisibleFish(pond) is { } target) { Tap(target); nextCast = pond.Elapsed + 4; }
            }
            float previousY = pond.HookY;
            base.OnUpdate(TimeSpan.FromSeconds(.1));
            if (!sawHookedFish && pond.HookY < previousY && pond.HookY > 330 && pond.HookX is > 160 and < 920)
            {
                sawHookedFish = true;
                yield return true;
                Capture("fishing-reel");
            }
            expressions.Add(pond.HeadFrame);
            if (!sawCatchStars && pond.CatchCount > 0)
            {
                sawCatchStars = true;
                yield return true;
                Capture("fishing-catch-stars");
            }
        }
        Require(pond.FinishedRound && pond.IsResult, "Natural end of a fishing round.");
        Require(rareStarted && pond.CaughtSpecialFish.Sum() == 1,
            $"Reach 60 kg and land one rare fish via touch ({pond.Weight} kg, {pond.Lives} hooks, {pond.Elapsed:F0}s).");
        int bursts = cues.Count(cue => cue == FishingSound.CatchStars) - starsBeforeRound;
        Require(sawCatchStars && expressions.Contains("fish_head2") && expressions.Contains("fish_head3") && bursts == pond.CatchCount,
            $"each landed fish emits one burst and the happy animation changes frames ({bursts}/{pond.CatchCount}; {string.Join(',', expressions)})");
        Require(!music.Value.IsPlaying && !cues.Contains(FishingSound.Result), "results stop the theme before the delayed cue");
        base.OnActiveChanged(false);
        base.OnUpdate(TimeSpan.FromSeconds(1));
        base.OnActiveChanged(true);
        Require(!music.Value.IsPlaying && !cues.Contains(FishingSound.Result), "refocusing the result keeps the theme stopped and resumes the cue timer");
        base.OnUpdate(TimeSpan.FromSeconds(.7));
        Require(!cues.Contains(FishingSound.Result), "the result cue waits for the first second");
        base.OnUpdate(TimeSpan.FromSeconds(.4));
        base.OnUpdate(TimeSpan.FromSeconds(1));
        Require(cues.Count(cue => cue == FishingSound.Result) == 1, "the result cue plays once");
        yield return true;
        Capture("fishing-results");
        Tap(new(954,731));
        base.OnUpdate(TimeSpan.FromSeconds(.02));
        Require(InManor && !Game.FishingPending && Game.Experience == xpBefore + pond.RewardXp &&
            Game.TotalFish == fishBefore + pond.CatchCount, "Settle the original per-fish XP and counts exactly once.");
        Require(Game.SpecialFishHistory.SequenceEqual(pond.CaughtSpecialFish), "Record the landed rare fish.");
        Require(FarmGame.TryLoad(home.Map, Storage.UserData.Read("manor/home.bin")!, CurrentTime, out var restored) &&
            restored.SpecialFishHistory.SequenceEqual(pond.CaughtSpecialFish), "Restore the trophy book.");
        Key((KeyCode)'F'); yield return true;
        var practice = ActiveFishing ?? throw new InvalidOperationException("Expected pond practice.");
        Require(practice.Practice, "The paid harvest leaves the pond in practice mode.");
        practice.Sound += cues.Add;
        Tap(new(902,629));
        for (int cast = 0; cast < 240 && !practice.IsResult; cast++)
        {
            Tap(new(180 + (cast % 6) * 128, 390 + (cast % 5) * 74));
            for (int tick = 0; tick < 12 && !practice.IsResult; tick++)
                base.OnUpdate(TimeSpan.FromSeconds(1));
        }
        Require(practice.IsResult && practice.Lives == 0, "Lose three hooks against the native pond hazards.");
        yield return true;
        Capture("fishing-practice-results");
        Tap(new(954,731)); yield return true;
        Require(practice.IsResult && ActiveFishing == practice,"The practice result has no live prize-confirm button.");
        Tap(new(980,40)); yield return true;
        Require(InManor && Game.Experience == xpBefore + pond.RewardXp && Game.TotalFish == fishBefore + pond.CatchCount,
            "Practice returns without duplicating the reward.");
        Require(Enum.GetValues<FishingSound>().All(cues.Contains), "All nine fishing, menu and result cues fired.");
        using var metadata = new MemoryStream(content.Data("Fishing_fishing_data"), false);
        var escape = FishingGame.Load(metadata, content.Picture("Fishing_fishing"), FishingRoundSeed);
        escape.Confirm();
        double recastAt = 0;
        for (int tick = 0; tick < 12000 && escape.Weight < 60 && !escape.IsResult; tick++)
        {
            if ((escape.CanCast || escape.Elapsed >= recastAt) && ChooseVisibleFish(escape) is { } target)
            {
                escape.Press(target.X, target.Y, 1024, 768);
                recastAt = escape.Elapsed + 4;
            }
            escape.Update(.1);
        }
        var escaping = escape.Swimmers.Single(fish => fish.Kind is >= 3 and <= 6);
        bool sawSadFrame = false;
        for (int tick = 0; tick < 600 && !escape.IsResult; tick++)
        {
            escape.Update(.1);
            sawSadFrame |= escape.HeadFrame == "fish_head4";
        }
        Require(escape.IsResult && escape.Lives > 0 && escape.CaughtSpecialFish.Sum() == 0 && sawSadFrame &&
            escaping.Position.X is < 0 or > 1024, "a rare fish that reaches the far shore ends the round while hooks remain");
        Console.WriteLine($"D3D11 fishing: paid lake, timed hazard dispatch, gold banner, rare catch and escape, hook stars, animated expressions, three-hook loss, delayed result audio, focus, nine cues, saved trophy and practice passed ({pond.CatchCount} fish, {pond.RewardXp} XP).");
    }
    private static void VerifyFishingHook(ManorContent content)
    {
        FishingGame Pond(int seed = 12341)
        {
            using var metadata = new MemoryStream(content.Data("Fishing_fishing_data"), false);
            var pond = FishingGame.Load(metadata, content.Picture("Fishing_fishing"), seed);
            pond.Confirm();
            return pond;
        }

        foreach (int direction in new[] { 1, -1 })
        {
            var fishPond = Pond();
            var fish = fishPond.Swimmers[0];
            fish.Direction = direction;
            fish.Position = new(498 + direction * 24, 400);
            fishPond.Press(498, 400, 1024, 768);
            fishPond.Update(.8);
            Require(fishPond.CatchCount == 0 && fishPond.HookY == 400, "A tail overlapping the line cannot take the hook.");
            // The 85x64 sprite is drawn at 80%. Its unscaled mouth ends 42.5 pixels from the center.
            fish.Position = new(498 - direction * 54, 455);
            fishPond.Update(.4);
            Require(fishPond.CatchCount == 1 && fishPond.Weight == 1 && fishPond.RewardXp == 4 &&
                fishPond.CanCast && fishPond.Swimmers[0].Direction == -direction,
                "The lower tip of the hook can catch either facing at the edge of the unscaled mouth.");
        }

        var hazards = Pond();
        var crab = hazards.Swimmers[9];
        crab.Position = new(430, 435);
        hazards.Swimmers[0].Position = new(498, 455);
        var sounds = new List<FishingSound>();
        hazards.Sound += sounds.Add;
        hazards.Press(498, 400, 1024, 768);
        hazards.Update(.4);
        Require(sounds.SequenceEqual([FishingSound.Hit]) && hazards.HookY == 400, "A crab wins simultaneous contact.");
        hazards.Press(700, 700, 1024, 768);
        hazards.Update(.44);
        Require(hazards.HookY == 400 && hazards.Lives == 3, "The hook blinks before reeling in.");
        hazards.Update(.3);
        Require(hazards.HookY is > 270 and < 310 && hazards.Lives == 3, "A broken hook returns at 400 pixels per second.");
        hazards.Update(.2);
        Require(hazards.CanCast && hazards.Lives == 2 && hazards.HookX == 498 && hazards.CatchCount == 0 &&
            hazards.Swimmers[9] == crab && sounds.Count == 1, "Only one life is lost on return and the same crab remains in play.");

        var tap = Pond();
        tap.Press(798, 440, 1024, 768);
        tap.Update(.2);
        tap.Press(528, 311, 1024, 768);
        tap.Update(.3);
        Require(tap.CanCast && tap.HookX == 528 && tap.HookY == 228, "A shallow tap redirects the moving boat without dropping the line.");
        tap.Press(528, 312, 1024, 768);
        tap.Update(.3);
        Require(!tap.CanCast && tap.HookY == 312, "Exactly one and a half wave heights permits a drop.");
        tap.Press(558, 754, 1024, 768);
        tap.Update(.1);
        Require(tap.HookX == 528 && tap.HookY is > 228 and < 312, "A waiting empty hook reels in before moving horizontally.");
        tap.Update(1);
        tap.Update(.3);
        Require(tap.HookX == 558 && tap.HookY == 754, "The second cast reaches the requested depth near the lake bottom.");

        var verified = new HashSet<int>();
        for (int seed = 0; seed < 128 && verified.Count < 4; seed++)
        {
            var challenge = Pond(seed);
            for (int i = 0; i < 20; i++)
            {
                var target = challenge.Swimmers[2];
                target.Position = new(498, 350);
                target.StartSwim(new(498, 350), null, 1);
                challenge.Press(498, 350, 1024, 768);
                challenge.Update(.45);
            }
            var gold = challenge.Swimmers.Single(f => f.Kind is >= 3 and <= 6);
            Require(challenge.Weight == 60 && challenge.RewardXp == 240 && !gold.Swimming,
                "The twentieth three-kilogram catch triggers the warning, without a reward for the golden fish yet.");
            if (!verified.Add(gold.Kind)) continue;
            for (int ticks = 0; ticks < 180 && !gold.Swimming; ticks++) challenge.Update(.1);
            Require(gold.Swimming, "The golden fish began its crossing.");
            foreach (var other in challenge.Swimmers.Where(f => f != gold))
            {
                other.Position = new(-180, 400);
                other.StartSwim(other.Position, null, 2);
            }
            gold.Position = new(498 - gold.Direction * 58, 400);
            gold.StartSwim(gold.Position, null, 2);
            challenge.Press(498, 400, 1024, 768);
            challenge.Update(.8);
            Require(challenge.Weight == 60 && challenge.RewardXp == 240 + 50 * (gold.Kind - 2) &&
                challenge.CaughtSpecialFish[gold.Kind - 3] == 1 && challenge.CatchCount == 21,
                "Each rare species records exactly one trophy catch and its own experience without adding weight.");
        }
        Require(verified.SetEquals([3, 4, 5, 6]), "All four rare rewards must be exercised.");
    }

    private static Vector2? ChooseVisibleFish(FishingGame pond)
    {
        Vector2? target = null;
        double best = double.MaxValue;
        foreach (var fish in pond.Swimmers)
        {
            if (fish.Kind >= 8 || pond.Weight >= 60 && (fish.IsOrdinary || !fish.Swimming)) continue;
            Vector2 position = fish.Position;
            float t = (position.Y - 228) / 500;
            // Aim just ahead of the center of the fish, on the side it is facing.
            for (int i = 0; i < 6; i++)
            {
                position = fish.PositionAt(t);
                position.X += 20 * fish.Direction;
                t = Math.Abs(position.X - pond.HookX) / 300 + (position.Y - 228) / 500;
            }
            float x = position.X, y = position.Y;
            if (x is < 31 or > 993) continue;
            bool hazard = false;
            foreach (var crab in pond.Swimmers)
            {
                if (crab.Kind < 8) continue;
                // Hazards use a top-left origin. Check their path throughout the drop.
                float arrival = Math.Abs(x - pond.HookX) / 300;
                for (float at = arrival; at < t + .25f; at += .05f)
                {
                    var p = crab.PositionAt(at);
                    float depth = Math.Min(y + 8, 228 + 500 * (at - arrival));
                    if (Math.Abs(x - (p.X + 60)) > 72 || Math.Abs(depth - p.Y) > 64) continue;
                    hazard = true;
                    break;
                }
                if (hazard) break;
            }
            if (hazard) continue;
            double score = t - fish.Kind * .8 - (fish.Kind >= 3 ? 100 : 0);
            if (score >= best) continue;
            best = score;
            target = new(x, y + 8);
        }
        return target;
    }

}
