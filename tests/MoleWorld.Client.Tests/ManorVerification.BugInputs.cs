using WindEngine.Input;
using WindEngine.Graphics.Imaging;
using System.Collections;
using System.Reflection;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Client.Bugs;
using WindEngine;
using WindEngine.Resources;

internal sealed partial class ManorVerification
{
    internal string? KitchenSession { get; init; }
    private IEnumerable<bool> VerifyKitchenSession(bool reloadKitchen)
    {
        Tile house = new(94, 9);
        if (!reloadKitchen)
        {
            using var content = new ManorContent(Resources);
            var scene = ManorScene.Load(content.Data("Manor_home"));
            var bakery = ManorCatalog.Default.Items.First(i => i.Field("game_id") == 2);
            var farm = FarmGame.CreateEstate(scene.Map, CurrentTime, [new(house, bakery.Id, 0, 4, 0)]);
            Require(farm.BeginFishing() && farm.CompleteFishing(0, 400_000), "unlock all four kitchen stages in this test profile");
            Storage!.UserData.Write("manor/home.bin", farm.Save());
        }
        else testTime = testTime.AddDays(3);
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(Game.FindArcadeRoom(2) == house, "original game_id 2 bakery");
        if (reloadKitchen)
        {
            Require(Game.TotalBugs == 22 && Game.ArcadeCooldownRemaining(house, CurrentTime) > 0 && !Game.BugsPending,
                "four cleared stages, room cooldown and settlement survive another Windows process");
            // Play again from the cooling bakery. Practice can advance the arcade goal without paying XP twice.
            int xp = Game.Experience;
            Tap(ToScreen(house)); Tap(new(791,680)); Key(KeyCode.Return);
            base.OnUpdate(TimeSpan.FromSeconds(.016));
            var practice = WorkshopBoard<BugGame>();
            Tap(new(512,384)); Tap(new(512,384));
            for (int i=0; i<51 && !practice.IsResult; i++) base.OnUpdate(TimeSpan.FromSeconds(1));
            Require(practice.Practice && practice.HitCount == 2 && practice.RewardXp == 10 && Game.BugsPending, "cooldown practice overlaps two beetles");
            Tap(new(980,40)); base.OnUpdate(TimeSpan.FromSeconds(.02));
            Require(!Game.BugsPending && Game.TotalBugs == 24 && Game.Experience == xp && InManor, "practice result closes without paying experience");
            Console.WriteLine("D3D11 kitchen reload: 22 insects persisted, bakery remained on cooldown, 2 practice catches paid zero XP.");
            yield break;
        }
        VerifyOriginalBugHits();
        VerifySnailHits();
        foreach (bool frame in VerifyKitchenStages(true)) yield return frame;
    }

    private IEnumerable<bool> VerifyKitchenStages(bool bakeryFixture)
    {
        void Tick(double seconds) => base.OnUpdate(TimeSpan.FromSeconds(seconds));
        for (int stage = 1; stage <= 4; stage++)
        {
            if (stage > 1) testTime = testTime.AddDays(1);
            if (bakeryFixture)
            {
                Tap(ToScreen(Game.FindArcadeRoom(2)!.Value)); Tap(new(854,657));
            }
            else { OpenGamesFromService(); Tap(new(360,632)); }
            for (int i = 1; i < stage; i++) Key(KeyCode.Right);
            Key(KeyCode.Return);
            Tick(.016);
            var board = WorkshopBoard<BugGame>();
            Require(Game.BugsPending && board.StageNumber == stage, "unlocked bug stage starts");
            int before = Game.TotalBugs, xp = Game.Experience, coins = Game.Coins;
            int count = 8 - stage, rate = new[] {5,15,25,40}[stage-1];
            if (stage == 2) for (int second = 0; second < 10; second++) Tick(1);
            yield return true;
            VerifyBugClockArt(Capture("bugs-" + stage));
            // Only observe positions for aiming. All damage, scoring and claims use production pointer input.
            var active = (IList)typeof(BugGame).GetField("insects",BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(board)!;
            FieldInfo at = active[0]!.GetType().GetField("Position")!;
            for (int second = 0; second <= 60 && !board.IsResult; second++)
            {
                var positions = active.Cast<object>().Select(insect=>(Vector2)at.GetValue(insect)!).ToArray();
                foreach (var point in positions)
                {
                    if (point.X < 1 || point.X >= 1023 || point.Y < 1 || point.Y >= 767 || point.X < 95 && point.Y < 80) continue;
                    int swings = stage == 2 ? 19 : stage == 3 ? 1 : 2;
                    for (int hit = 0; hit < swings; hit++) Tap(point);
                }
                Tick(1);
            }
            Require(board.IsResult && board.CompletedRound && board.HitCount == count && board.ClearedStage == stage &&
                board.RewardCoins == 0 && board.RewardXp == count * rate + (int)Math.Ceiling(board.SecondsLeft),
                $"all native insects in stage {stage}: hits={board.HitCount}, seconds={board.SecondsLeft}, xp={board.RewardXp}");
            Require(Game.BugsPending && Game.TotalBugs == before && Game.Experience == xp, "no payout before receipt dismissal");
            if (bakeryFixture && stage == 4) { yield return true; Capture("bugs-kitchen-earned"); }
            Tap(board.Practice ? new(980,40) : new(953,732));
            Tick(.016);
            DismissWorkshopNotices();
            Require(InManor && !Game.BugsPending && Game.TotalBugs == before + count && Game.Coins == coins &&
                Game.Experience == xp + (board.Practice ? 0 : board.RewardXp) && !Game.CompleteBugs(count, 1, 0, stage),
                "settlement is credited once after a real close button");
            Console.WriteLine($"D3D11 bug stage {stage}: {count} caught, {board.RewardXp} result XP, {Game.Experience-xp} credited, practice={board.Practice}.");
        }
    }

    private void VerifyOriginalBugHits()
    {
        using var data = Resources.Get<BinaryResource>(new("mole", "Bugs_data")).Load();
        using var atlas = Resources.Get<Image>(new("mole", "Bugs_sheet")).Load();
        using var source = new MemoryStream(data.Value.Bytes.ToArray());
        var bugs = BugGame.Load(source, atlas.Value, seed: 17, manorLevel: 10);
        var ambient = new List<int>();
        var effects = new List<int>();
        bugs.AmbienceChanged += ambient.Add;
        bugs.Sound += effects.Add;
        bugs.Confirm();
        Require(bugs.HasPlayed && ambient.SequenceEqual(new[] { 97 }), "Original level 1 kitchen loop.");
        void Tap(float x, float y) { bugs.Press(x, y, 1024, 768); bugs.Release(x, y, 1024, 768); }
        // Two beetles spawn together at half the iPad width and height. No clock elapses between these inputs.
        Tap(558, 384); Tap(558, 384);
        Require(bugs.HitCount == 0, "46 px is outside the native 45.6 px first-stage hit box.");
        bugs.Press(512, 384, 1024, 768);
        Require(bugs.HitCount == 0, "Contact begins without swatting.");
        bugs.Release(600, 384, 1024, 768);
        Tap(557, 429);
        Require(bugs.HitCount == 0, "A beetle survives the first valid swat.");
        Tap(557, 429);
        Require(bugs.HitCount == 2 && effects.Count(x => x == 67) == 5, "Two overlapping beetles caught with two release hits.");
        for (int i = 0; i < 51; i++) bugs.Update(1);
        Require(bugs.IsResult && bugs.ClearedStage == 1 && bugs.RewardXp == 10 && bugs.RewardCoins == 0 &&
            effects.Contains(101) && effects.Contains(64) && effects.Contains(65) && ambient[^1] == 0, "Timer expiry, native score and audio stop.");
    }

    private void VerifySnailHits()
    {
        using var data = Resources.Get<BinaryResource>(new("mole", "Bugs_data")).Load();
        using var atlas = Resources.Get<Image>(new("mole", "Bugs_sheet")).Load();
        using var source = new MemoryStream(data.Value.Bytes.ToArray());
        var board = BugGame.Load(source, atlas.Value, seed: 17, manorLevel: 6);
        board.ChooseRelative(1);
        var ambient = new List<int>();
        var effects = new List<int>();
        board.AmbienceChanged += ambient.Add;
        board.Sound += effects.Add;
        board.Confirm();
        var snails = (IList)typeof(BugGame).GetField("insects",BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(board)!;
        FieldInfo at = snails[0]!.GetType().GetField("Position")!;
        for (int sec = 0; sec < 44; sec++)
        {
            var points = snails.Cast<object>().Select(i=>(Vector2)at.GetValue(i)!).ToArray();
            foreach (var p in points)
            {
                Vector2 target = p + new Vector2(74, 74);
                if (target.X is < 2 or > 1021 || target.Y is < 2 or > 765 ||
                    points.Any(other => other != p && MathF.Abs(other.X - target.X) < 80 && MathF.Abs(other.Y - target.Y) < 80)) continue;
                void Swat(Vector2 hit) { board.Press(hit.X,hit.Y,1024,768); board.Release(hit.X,hit.Y,1024,768); }
                Swat(target + new Vector2(1,0));
                Require(!effects.Contains(76), "75 px misses the snail");
                for (int i = 0; i < 18; i++) Swat(target);
                Require(board.HitCount == 0 && effects.Count(x => x == 76) == 15, "18 hits, 15 shell sounds, final vulnerable sprite");
                Swat(target);
                Require(board.HitCount == 1 && effects.Count(x => x == 72) == 1 && ambient.SequenceEqual(new[]{74}), "19th diagonal 74-px hit catches one snail");
                return;
            }
            board.Update(1);
        }
        throw new InvalidOperationException("No isolated snail on the visible original countertop.");
    }

    private void VerifyBugClockArt(int[] screen)
    {
        using var data = Resources.Get<BinaryResource>(new("mole", "Bugs_data")).Load();
        using var document = JsonDocument.Parse(data.Value.Bytes);
        var r = document.RootElement.GetProperty("timeleft1").EnumerateArray().Select(x => x.GetInt32()).ToArray();
        MatchScreenArt(screen, "Bugs_sheet", 934 - r[2], 20, 8, new Rect(r[0], r[1], r[2], r[3]));
    }
}
