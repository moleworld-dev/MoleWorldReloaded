using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyMiningPick(bool isReload)
    {
        if (!isReload)
        {
            using var content = new ManorContent(Resources);
            var map = ManorScene.Load(content.Data("Manor_home")).Map;
            var noMine = FarmGame.CreateEstate(map,CurrentTime,[]);
            var wallet = typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!;
            wallet.SetValue(noMine,20);
            Require(!noMine.BuyMiningPick() && noMine.BonusCurrency == 20,"purchase requires mine 6004");
            var manor = FarmGame.CreateEstate(map,CurrentTime,[new(new(94,9),6004,0,0,0)]);
            Require(!manor.BuyMiningPick() && !manor.HasMiningPick,"purchase requires 20 shells");
            Require(manor.BeginFishing() && manor.CompleteFishing(0,400_000),"open the ordinary mining selector in this fixture");
            wallet.SetValue(manor,20);
            Storage!.UserData.Write("manor/home.bin",manor.Save());
        }
        Tap(new(512,686));
        if (InCampaign) Key(KeyCode.Escape);
        Require(InManor && Game.OwnedCount(6004) == 1, "open saved estate with a completed mine");
        if (!isReload)
        {
            Require(!Game.HasMiningPick, "older inventory has no pick");
            foreach (bool frame in CheckMineHits(13,false)) yield return frame;
            foreach (bool frame in CheckMineHits(14,true)) yield return frame;
            Key((KeyCode)'B');
            SelectStoreItem(FarmGame.MiningPickId);
            yield return true;
            Capture("mining-pick-shop");
            int shells=Game.BonusCurrency;
            Tap(new(266,683)); Tap(new(266,683));
            Require(!InManor && !Game.HasMiningPick && Game.BonusCurrency == shells, "repeated buy input cannot bypass confirmation");
            Tap(new(447,464));
            Require(InManor && Game.HasMiningPick && Game.BonusCurrency == shells-20,
                "confirmed pick purchase debits 20 shells exactly once and returns to the map");
        }
        else Require(Game.HasMiningPick && Game.BonusCurrency == int.Parse(File.ReadAllText(Path.Combine(runRoot,"pick-balance")),System.Globalization.CultureInfo.InvariantCulture),
            "the tool unlock and the 20-shell debit must survive a process restart");
        Require(Game.OwnedCount(FarmGame.MiningPickId) == 1 && Game.InventoryCount(FarmGame.MiningPickId) == 0 &&
            !Game.CanPreviewPlacement(null, Game.Map.Spawn, FarmGame.MiningPickId, false, false) &&
            !ManorStore.Merchandise(Game, 19).Any(item => item.Id == FarmGame.MiningPickId),
            "the pick is an invisible unlock and does not appear as harvested or placeable stock");
        foreach (bool frame in CheckMineHits(6,false)) yield return frame;
        foreach (bool frame in CheckMineHits(7,true)) yield return frame;
        if (!isReload) File.WriteAllText(Path.Combine(runRoot,"pick-balance"),Game.BonusCurrency.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Console.WriteLine(isReload ? "D3D11 mining tool: a new process restored the pick and seven-hit swing."
            : "D3D11 mining tool: mine prerequisite, price, one-time purchase, ordinary fourteen-hit and golden seven-hit swings passed.");
    }

    private IEnumerable<bool> CheckMineHits(int count,bool breaks)
    {
        int before = Game.TotalMining;
        OpenGamesFromService(); Tap(new(650,625)); Key(KeyCode.Return);
        base.OnUpdate(TimeSpan.FromSeconds(.02));
        Require(Game.MiningPending,"start mining");
        var round=WorkshopBoard<MoleWorld.Client.Mining.MiningGame>();
        yield return true;
        var pixels = new int[Width*Height];
        Render.GraphicsDriver.GetImageData(FrameImage,pixels);
        VerifyWorkshopSprite(pixels,"Mining","timeleft1",830,20);
        VerifyWorkshopSprite(pixels,"Mining","clock_5",946,20);
        VerifyWorkshopSprite(pixels,"Mining","clock_9",970,20);
        // Both original ore1_1 and ore2_1 have large flat #99bbbb top facets.
        // A patch of that exact colour is absent from the original rock-wall background.
        var ore = LocateOre(pixels);
        for (int i=0; i<count; i++)
        {
            Tap(ore);
            if (i==count-1 && count==7)
            {
                yield return true;
                Capture("mining-pick-gold");
            }
            base.OnUpdate(TimeSpan.FromSeconds(.315));
        }
        for (int i=0;i<61 && !round.IsResult;i++) base.OnUpdate(TimeSpan.FromSeconds(1));
        Require(round.CompletedRound,"ore result reached the 59-second deadline");
        Key(KeyCode.Return);
        base.OnUpdate(TimeSpan.FromSeconds(.02));
        Require(breaks ? Game.TotalMining > before : Game.TotalMining == before,
            $"original ore durability after {count} pointer strikes");
        DismissWorkshopNotices();
        Require(InManor,$"return to manor after mining ({count} strikes, closed={round.IsClosed}, result={round.IsResult})");
    }
}
