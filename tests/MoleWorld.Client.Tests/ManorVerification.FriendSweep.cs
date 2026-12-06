using System.Globalization;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? SweepSession { get; init; }

    private IEnumerable<bool> EnterSiltEstate(bool winter)
    {
        Require(InManor, "start the visit at the home HUD");
        Tap(new(81, 710));
        Tap(new(585, 512));
        Tap(winter ? new(182, 466) : new(341, 148));
        yield return true;
    }

    private void ExitSiltEstate()
    {
        for (int i = 0; i < 4 && !InManor; i++) Key(KeyCode.Escape);
        Require(InManor, "departed the NPC estate through its normal back action");
    }

    private IEnumerable<bool> PanToSweepRoom(Vector2 world)
    {
        // Traverse the archived winter estate using the same directional input as a player.
        for (int i = 0; i < 45; i++)
        {
            Vector2 before = GuestVisitCamera;
            Vector2 p = world - before;
            if (p.X < 370) Key(KeyCode.Left);
            if (p.X > 680) Key(KeyCode.Right);
            if (p.Y < 240) Key(KeyCode.Up);
            if (p.Y > 600) Key(KeyCode.Down);
            if (before == GuestVisitCamera) break;
        }
        yield return true;
    }

    private void SweepTouch(Vector2 position, InputTouchState state)
    {
        var scales = Render.ScreenScales;
        var p = new InputPoint(scales.TransX + position.X * scales.ScaleRatioX, scales.TransY + position.Y * scales.ScaleRatioY);
        Input.Dispatch(InputEvent.Touch(new(7, p, p, state != InputTouchState.Pressed, state)));
    }

    private IEnumerable<bool> VerifyFriendSweep(bool restart)
    {
        const int firstRoom = 775, secondRoom = 796;
        string checkpoint = Path.Combine(runRoot, "sweep-checkpoint.txt");
        if (!restart)
        {
            PrepareResidentCampaign();
            using var art = new ManorContent(Resources);
            var scene = ManorScene.Load(art.Data("Manor_home"));
            var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
            // Keep this isolated visitor clear of a level-up between the grade-6 and grade-4 rooms.
            Require(fixture.BeginFishing() && fixture.CompleteFishing(1, 10000), "prepared a visitor by receiving game XP");
            fixture.UpdateAchievements(0);
            Storage.UserData.Write("manor/home.bin", fixture.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        }
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        foreach (bool step in EnterSiltEstate(true)) yield return step;

        if (restart)
        {
            int[] previous = File.ReadAllLines(checkpoint).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            Require(Game.Experience == previous[0] && Game.Coins == previous[1] && Game.BonusCurrency == previous[2],
                "cold process restored immediate room XP, coins and shells");
            Require(GuestSweepTargets.Count == 0 && GuestSweepFlags.Count == 0, "returning to the visited winter friend does not generate new sweep flags");
            var world = new Vector2(previous[3], previous[4]);
            foreach (bool step in PanToSweepRoom(world)) yield return step;
            Tap(world - GuestVisitCamera);
            Require(!IsSweepingGuestHouse && Game.Experience == previous[0], "tapping the same room again cannot award XP");
            yield return true;
            Capture("sweep-winter-reloaded");
            ExitSiltEstate();
            foreach (bool step in EnterSiltEstate(false)) yield return step;
            Require(GuestSweepTargets.Count == 0 && GuestSweepFlags.Count == 0 && Game.Experience == previous[0],
                "switching to the same friend's summer estate on the same manor day cannot reset cleaning eligibility");
            Console.WriteLine($"Cold restart: XP={Game.Experience}, beans={Game.Coins}, shells={Game.BonusCurrency}; same-room retap and same-owner summer visit issued no prize.");
            yield break;
        }

        Require(GuestSweepTargets.Select(x => x.Room).Order().SequenceEqual([firstRoom, secondRoom]),
            "loaded the two original winter residential instances, 775 (state 6) and 796 (state 4)");
        Vector2 first = GuestSweepTargets.Single(t => t.Room == firstRoom).World;
        foreach (bool step in PanToSweepRoom(first)) yield return step;
        var flag = GuestSweepFlags.Single(x => x.Room == firstRoom).Point;
        int xp = Game.Experience, coins = Game.Coins, shells = Game.BonusCurrency;
        Capture("sweep-winter-first-visit");
        SweepTouch(flag, InputTouchState.Pressed);
        Require(!IsSweepingGuestHouse && Game.Experience == xp, "finger down alone cannot accept the sweep");
        SweepTouch(flag, InputTouchState.Invalid);
        SweepTouch(flag, InputTouchState.Released);
        Require(!IsSweepingGuestHouse && Game.Experience == xp, "a cancelled contact grants no experience");
        ExitSiltEstate();
        foreach (bool step in EnterSiltEstate(true)) yield return step;
        Require(GuestSweepTargets.Count == 2, "leaving before sweeping preserves the visit's cleaning eligibility");
        foreach (bool step in PanToSweepRoom(first)) yield return step;
        flag = GuestSweepFlags.Single(x => x.Room == firstRoom).Point;
        SweepTouch(flag, InputTouchState.Pressed);
        SweepTouch(flag, InputTouchState.Released);
        Require(IsSweepingGuestHouse && Game.Experience == xp + 30 && Game.Coins == coins && Game.BonusCurrency == shells,
            "releasing the grade-6 room flag grants exactly 30 XP at animation start");
        Tap(flag);
        Require(Game.Experience == xp + 30, "duplicate click during the broom animation cannot pay twice");
        base.OnUpdate(TimeSpan.FromSeconds(.36));
        yield return true;
        Capture("sweep-broom");
        for (int i = 0; i < 30 && IsSweepingGuestHouse; i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
        Require(!IsSweepingGuestHouse && Game.Experience == xp + 30 && GuestSweepFlags.All(x => x.Room != firstRoom),
            "five animation cycles remove the marker without granting the displayed XP twice");
        yield return true;
        Capture("sweep-completed-xp");

        Vector2 second = GuestSweepTargets.Single(t => t.Room == secondRoom).World;
        foreach (bool step in PanToSweepRoom(second)) yield return step;
        flag = GuestSweepFlags.Single(x => x.Room == secondRoom).Point;
        Vector2 releaseWorld = GuestVisitCamera + flag;
        Tap(flag);
        Require(IsSweepingGuestHouse && Game.Experience == xp + 40 && Game.Coins == coins && Game.BonusCurrency == shells,
            "the other originally generated flag remains available in this visit and pays exactly 10 XP");
        ExitSiltEstate();
        Require(!IsSweepingGuestHouse && Game.Experience == xp + 40, "leaving mid-animation keeps the second award");
        File.WriteAllLines(checkpoint, [Game.Experience.ToString(), coins.ToString(), shells.ToString(),
            ((int)releaseWorld.X).ToString(), ((int)releaseWorld.Y).ToString()]);
        Console.WriteLine($"Winter friend cleaning: cancelled before release XP={xp}; room {firstRoom} +30, room {secondRoom} +10, XP={Game.Experience}; left during second animation, beans={coins}, shells={shells}.");
    }
}
