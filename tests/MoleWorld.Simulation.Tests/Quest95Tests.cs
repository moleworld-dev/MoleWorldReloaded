using MoleWorld.Simulation;

internal static class Quest95Tests
{
    private static readonly Tile Steps = new(137, 11);
    private const int Level22Xp = 598850;

    internal static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(185, 36, new(132,13), [], [Steps]);
        FarmGame game = LivestockTests.FundedProfile(map, now, quest: 94, xp: 500000);
        void Advance(int seconds)
        {
            now = now.AddSeconds(seconds);
            game.Update(1000, now);
        }
        void Build()
        {
            Check(game.SelectConstruction(FarmGame.HighlandStepsId) && game.PlaceConstruction(Steps, now), "buy and place permitted highland steps");
            Advance(0);
        }
        void Earn(int xp) => Check(game.BeginFishing() && game.CompleteFishing(1, xp - game.Experience), "independent XP gain");
        void Reload(byte[] save)
        {
            Check(FarmGame.TryLoad(map, save, now, out var restored), "load saved estate");
            game = restored;
        }
        void ClaimOnce()
        {
            int xp = game.Experience, shells = game.BonusCurrency;
            Check(game.ActiveQuestId == 95 && game.CanClaimQuest && game.QuestProgress == 1, "eligible existing steps can be claimed");
            Check(game.ClaimQuest() && game.ActiveQuestId == 96 && game.Experience == xp + 970 &&
                game.BonusCurrency == shells, "manual claim pays exactly the original 970 XP once");
            Reload(game.Save());
            Check(!game.ClaimQuest() && game.ActiveQuestId == 96 && game.Experience == xp + 970 && game.OwnedCount(16001) == 1,
                "no automatic or duplicate reward after reload");
        }

        Check(game.Level == 21 && game.DispatchResidents(now), "level 21 starts the original quest 94");
        Advance(79200);
        Check(game.ClaimQuest() && game.ActiveQuestId == 95 && game.Level == 21, "enter 95 below its level gate");
        Build(); Advance(7200);
        Check(game.OwnedCount(16001) == 1 && !game.CanClaimQuest && game.QuestProgress == 0, "built at 21 remains gated");
        Earn(Level22Xp - 1); Reload(game.Save());
        Check(game.Level == 21 && !game.CanClaimQuest && game.QuestProgress == 0, "one XP below level 22 after reload");
        Earn(Level22Xp);
        Check(game.Experience == Level22Xp, "no automatic quest payout when reaching the level");
        ClaimOnce();

        game = LivestockTests.FundedProfile(map, now, quest: 95, xp: Level22Xp - 1);
        Earn(Level22Xp); Reload(game.Save());
        Check(!game.CanClaimQuest && game.QuestProgress == 0, "no steps at level 22 and after reload");
        Build(); Advance(7199); Reload(game.Save());
        Check(game.GetLand(Steps) == LandStage.Building && !game.CanClaimQuest, "pending steps do not count as owned");
        game.Update(0,now.AddMilliseconds(100));
        now = now.AddMilliseconds(1100);
        game.Update(0,now);
        ClaimOnce();

        Console.WriteLine("Quest 95 passed. Claimed 94, finished 16001 at 21, checked 598849 and 598850 XP, excluded missing/unfinished steps, manually awarded 970 XP exactly once.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
