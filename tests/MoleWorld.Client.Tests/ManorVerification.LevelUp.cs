using WindEngine.Input;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? LevelSession { get; init; }

    private IEnumerable<bool> VerifyLevelUp(bool resume)
    {
        if (!resume && LevelSession == "level-up") PrepareResidentCampaign();
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        if (LevelSession == "level-up-settled")
        {
            for (int i = 0; i < 6; i++) yield return true;
            if (InMainQuestDialog) Key(KeyCode.Escape);
            Require(InManor && DisplayedManorLevel == null && Game.Level == 2 && Game.BonusCurrency == 1,
                "the acknowledged level stays closed after a new process");
            Console.WriteLine("D3D11 acknowledged level does not recur or pay twice after restarting.");
            yield break;
        }
        if (!resume)
        {
            if (Game.CanAcceptQuest) Require(Game.AcceptQuest(CurrentTime), "accept the opening field quest");
            Require(Game.Level == 1 && Game.BonusCurrency == 0 && Game.SelectConstruction(FarmGame.LandId), "original estate before level two");
            var sites = from y in Enumerable.Range(0, Game.Map.Height)
                        from x in Enumerable.Range(0, Game.Map.Width)
                        let t = new Tile(x, y)
                        orderby Vector2.DistanceSquared(ToScreen(t), new(512, 450))
                        select t;
            int built = 0;
            Tile field = default;
            foreach (var site in sites)
            {
                if (Game.IsWalkBlocked(site) || Game.GetStructureId(site) != 0 || !Game.PlaceConstruction(site, CurrentTime)) continue;
                testTime = testTime.AddMilliseconds(FarmGame.PlowCallMilliseconds);
                Require(Game.AssignPlowWorker(site, site, CurrentTime), "a resident accepts the field job");
                testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.PlowWorkers[site].EndsAt);
                Game.Update(0, CurrentTime);
                Require(Game.GetLand(site) == LandStage.Ready, "the resident has completed the field");
                if (++built == 2) { field = site; break; }
            }
            Require(Game.Coins == 280 && Game.Experience == 20 && Game.CanClaimQuest, $"two real fields earned twenty XP (built {built}, coins {Game.Coins}, XP {Game.Experience}, quest {Game.ActiveQuestId}, ready {Game.CanClaimQuest})");
            Key(KeyCode.Tab);
            Require(InMainQuestDialog, "the main quest owns the first reward button");
            Tap(new(893, 703));
            if (Game.CanAcceptQuest) Require(Game.AcceptQuest(CurrentTime), "accept the spinach quest");
            Require(Game.ActiveQuestId == 2 && Game.Experience == 35 && Game.Click(field, CurrentTime), "plant in a paid field");
            Game.Update(120, CurrentTime);
            Require(Game.CanClaimQuest, "real spinach planting satisfies the second quest");
            Key(KeyCode.Tab);
            Require(InMainQuestDialog, "the main quest owns the second reward button");
            Tap(new(893, 703));
            Require(Game.Experience == 50 && Game.Level == 2 && Game.BonusCurrency == 1 &&
                DisplayedManorLevel == null && Game.ActiveQuestId == 3 && InManor,
                "the quest release pays its reward and does not also acknowledge the level-up");
        }
        for (int i = 0; !DisplayedManorLevel.HasValue && i < 100; i++) yield return true;
        Require(DisplayedManorLevel == 2 && Game.BonusCurrency == 1, "unacknowledged level two shows once with its real reward");
        Tap(new(512, 282));
        Require(DisplayedManorLevel == 2, "background tap cannot close or interact with the estate");
        if (resume)
        {
            UI.HandleGamepadState(new(71, InputGamePadButtons.None, default), 0);
            UI.HandleGamepadState(new(71, InputGamePadButtons.A, default), 1d / 60);
            UI.HandleGamepadState(new(71, InputGamePadButtons.None, default), 2d / 60);
            yield return true;
            Require(DisplayedManorLevel == null && Game.BonusCurrency == 1 &&
                BitConverter.ToInt32(Storage!.UserData.Read("manor/home-level.bin")!) == 2, "controller confirmation records the window without repaying");
            if (!InMainQuestDialog) Key(KeyCode.Tab);
            yield return true;
            Require(InMainQuestDialog && DisplayedManorLevel == null && Game.ActiveQuestId == 3, "task input resumes");
        }
        else
        {
            Capture("manor-level-up");
            for (int i = 0; i < 28; i++) yield return true;
            Capture("manor-level-up-flowers");
        }
        Console.WriteLine($"D3D11 original manor level-up ({(resume ? "reload and confirm" : "real XP and pending reward")}) passed.");
    }
}
