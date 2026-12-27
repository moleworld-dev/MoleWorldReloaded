using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyMemberHarvest(bool restart)
    {
        const int cabbageId = 3004, goldCard = 20203;
        testTime = new(2026, 1, 8, restart ? 9 : 8, restart ? 1 : 0, 0, TimeSpan.FromHours(8));
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        Tile bed = scene.InitialObjects.Single(o => o.Id == FarmGame.LandId).Site;
        string balances = Path.Combine(runRoot, "member-harvest-balances.txt");
        if (!restart)
        {
            PrepareResidentCampaign();
            var farm = FarmGame.CreateEstate(scene.Map, testTime, scene.InitialObjects.Select(o =>
                o.Site == bed ? o with { Crop = 0, AgeSeconds = 0 } : o));
            Require(farm.BeginFishing() && farm.CompleteFishing(1, 207250), "prepare the isolated member estate");
            farm.UpdateAchievements(0);
            Require(farm.Level == 18 && farm.BuyBoostCard(goldCard, testTime), "level-18 fixture with the paid three-hour gold card");
            Storage.UserData.Write("manor/home.bin", farm.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.Level == 18 && Game.GetActiveBoostCard(false, CurrentTime) == goldCard &&
            Game.GetActiveBoostCard(true, CurrentTime) == 0, "level 18, tier-three member, gold boost only");
        if (restart)
        {
            int[] expected = File.ReadAllLines(balances).Select(int.Parse).ToArray();
            Require(Game.Coins == expected[0] && Game.Experience == expected[1] && Game.BonusCurrency == expected[2] &&
                Game.InventoryCount(cabbageId) == expected[3] && Game.GetPlot(bed, CurrentTime) == CropStage.Empty,
                "the second process restores the exact payout, inventory and empty field");
            Capture("member-cabbage-reloaded");
            Console.WriteLine($"Cold restart: {Game.Coins} beans, {Game.Experience} XP, {Game.BonusCurrency} shells, {Game.InventoryCount(cabbageId)} cabbage.");
            yield break;
        }

        Tap(ToScreen(bed)); yield return true;
        Require(ChoosingSeed, "open the empty field's original crop catalogue");
        for (int i = 0; i < 12 && FocusedFieldSeedId != cabbageId; i++) Key(KeyCode.Down);
        Require(FocusedFieldSeedId == cabbageId, "selected 大白菜");
        yield return true;
        int[] seedPage = Capture("member-cabbage-catalogue");
        CheckOriginalCabbageNumbers(art, seedPage);
        int beans = Game.Coins, xp = Game.Experience, stock = Game.InventoryCount(cabbageId), shells = Game.BonusCurrency;
        Key(KeyCode.Return); yield return true;
        Require(InManor && Game.GetPlantId(bed) == cabbageId && Game.Coins == beans - 3 && Game.Experience == xp,
            "the catalogue's three-bean price is charged on planting");
        testTime = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[bed].EndsAt);
        base.OnUpdate(TimeSpan.FromMilliseconds(20));
        Require(Game.GetPlot(bed, CurrentTime) == CropStage.Mature, "cabbage matured while the gold card remained active");
        Rect flag = CropFlagAt(bed);
        yield return true;
        Capture("member-cabbage-ready");
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        Require(Game.Coins == beans - 3 + 15 && Game.Experience == xp + 48 && Game.InventoryCount(cabbageId) == stock + 1 &&
            Game.BonusCurrency == shells && Game.GetPlot(bed, CurrentTime) == CropStage.Empty,
            "gold: ceil(11 × 1.20) = 14, then floor(14 × 1.08) = 15; XP: floor(45 × 1.08) = 48");
        yield return true;
        Capture("member-cabbage-collected");
        File.WriteAllLines(balances, [Game.Coins.ToString(), Game.Experience.ToString(), shells.ToString(), Game.InventoryCount(cabbageId).ToString()]);
        Console.WriteLine($"Seed list: 11 beans, 45 XP; sow: {beans} -> {beans - 3} beans; harvest: {beans - 3} -> {Game.Coins} beans, {xp} -> {Game.Experience} XP, {stock} -> {Game.InventoryCount(cabbageId)} cabbage.");
    }

    private void CheckOriginalCabbageNumbers(ManorContent art, int[] frame)
    {
        // CropSelect.table:cellAtIndex: shows base values. Match the actual digits against the engine font.
        using var hud = new ManorHud(Fonts, art);
        // CropViewLayer table:cellAtIndex: (0x92c5c), iPad numeric labels.
        const int w = 48, h = 54, font = 16;
        using var target = Render.GraphicsDriver.CreateRenderTarget(w, h);
        var graphics = Render.CreateGraphics(target);
        graphics.Color = Color.Black;
        graphics.FillRect(0, 0, w, h);
        var ink = new Color(255, 255, 204);
        hud.Text(graphics, "11", 0, 0, font, ink);
        hud.Text(graphics, "45", 0, 25, font, ink);
        var expected = new int[w * h];
        Render.GraphicsDriver.GetImageData(target, expected);
        int top = 202 - hud.LineHeight(font) / 2;
        for (int row = 0; row < 2; row++)
        {
            int solid = 0, matches = 0;
            for (int y = row * 25; y < (row + 1) * 25; y++)
                for (int x = 0; x < w; x++)
                {
                    int pixel = expected[y * w + x];
                    if (((pixel >> 8) & 255) < 243) continue;
                    int actual = frame[(top + y) * Width + 939 + x];
                    solid++;
                    if (Math.Abs((actual & 255) - (pixel & 255)) <= 16 &&
                        Math.Abs(((actual >> 8) & 255) - ((pixel >> 8) & 255)) <= 16 &&
                        Math.Abs(((actual >> 16) & 255) - ((pixel >> 16) & 255)) <= 16) matches++;
                }
            Require(solid >= 16 && matches >= solid * .97, $"cabbage catalogue row {row} original digits ({matches}/{solid})");
        }
    }
}
