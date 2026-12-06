using MoleWorld.Simulation;

internal static class PrincessTests
{
    internal static void Run(DateTimeOffset now)
    {
        var map = new FarmMap(85, 45, new(35, 22), []);
        var game = LivestockTests.FundedProfile(map, now, shells: 100);
        Tile villa = new(40, 20);
        Check(!game.PrincessInManor && game.PrincessGiftRemaining(now) == -1, "no villa");
        Check(game.SelectConstruction(FarmGame.PrincessVillaId) && game.PlaceConstruction(villa, now), "shop purchase");
        game.Update(100, now);
        Check(game.BonusCurrency == 50 && game.PrincessInManor && game.PrincessGiftRemaining(now) == 21600,
            "50 shells, first six-hour timer");
        Check(game.ReceivePrincessGift(3, now.AddSeconds(21599)) == 0, "early gift");
        now = now.AddHours(6);
        Check(game.ReceivePrincessGift(0, now) == 0 && game.PrincessGiftRemaining(now) == 0, "out of range keeps gift");
        for (int i = 0; i < 5; i++) Check(game.RecruitResident(), "recruit recipient");
        int xp = game.Experience;
        Check(game.ReceivePrincessGift(8, now) == 150 && game.Experience == xp + 150, "six original XP recipients");
        Check(game.MoveStructure(villa, new(43, 24), now), "move villa");
        Check(FarmGame.TryLoad(map, game.Save(), now.AddHours(1), out var reloaded) && reloaded.PrincessInManor &&
            reloaded.PrincessGiftRemaining(now.AddHours(1)) == 18000 && reloaded.ReceivePrincessGift(4, now) == 0,
            "persisted NPC cooldown after relocation and reload");
        Check(reloaded.ReceivePrincessGift(2, now.AddHours(6)) == 50, "next ceremony");
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException("Princess: " + message);
    }
}
