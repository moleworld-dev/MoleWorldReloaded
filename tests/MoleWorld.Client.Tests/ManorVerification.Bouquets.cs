using WindEngine.Input;
using Vector2 = System.Numerics.Vector2;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal bool BouquetReload { get; init; }

    private IEnumerable<bool> VerifyBouquetReload()
    {
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(InManor && Game.OwnedCount(3201) == 1 && Game.InventoryCount(3201) == 0 &&
            Game.BouquetsForSilt.GetValueOrDefault(3201) == 1, "fresh process recovers both bouquet destinations");
        using var content = new ManorContent(Resources);
        var initial = ManorScene.Load(content.Data("Manor_home")).InitialObjects;
        Tap(ToScreen(initial.Single(o => o.Id == 6001).Site));
        yield return true;
        Require(!InManor, "reopen the constructed flower studio");
        Tap(new(56,250));
        yield return true;
        Capture("flower-studio-reload");
        Tap(new(204,195));
        Require(!InManor && Game.InventoryCount(3201) == 0, "gifted or placed products cannot be placed again after reload");
        Tap(new(980,45));
        Require(InManor, "original studio close returns to the estate");
        Console.WriteLine("D3D11 second process restored the placed bouquet and Silt's gift, with an empty product inventory.");
    }

    private IEnumerable<bool> VerifyBouquets()
    {
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var objects = scene.InitialObjects.Select(o => o.Id switch
        {
            1001 => o with { Id = 2001, Crop = 0 }, 6001 => o with { Id = FarmGame.FlowerStudioId }, _ => o
        }).ToArray();
        var house = objects.Single(o => o.Id == FarmGame.FlowerStudioId).Site;
        var bed = objects.Single(o => o.Id == 2001).Site;
        var farm = FarmGame.CreateEstate(scene.Map, CurrentTime, objects);
        SetFixtureBalance(farm, coins: 10_000, experience: 3_500_000, shells: 50);
        foreach (var m in FarmGame.BouquetRecipes[0].Materials)
        {
            Require(farm.SelectPlant(m.Id), "select original flower seed");
            for (int i = 0; i < m.Count * 2; i++)
            {
                Require(farm.Click(bed, CurrentTime), "flower bed accessible");
                farm.Update(120, CurrentTime);
                testTime = CurrentTime.AddSeconds(ManorCatalog.Default.FindItem(m.Id)!.BuildSeconds);
                Require(farm.Click(bed, CurrentTime), "gather real flower");
                farm.Update(120, CurrentTime);
            }
        }
        Storage!.UserData.Write("manor/home.bin", farm.Save());
        Require(NightEffectsEnabled,"night effects are on before growing the two-form flower");
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Tap(ToScreen(house));
        Require(!InManor, "tap built studio in estate");
        yield return true;
        var firstPage = Capture("flower-studio");
        var recipe = FarmGame.BouquetRecipes[0];
        Require(recipe.Id == 3201 && recipe.Materials.SequenceEqual(new FlowerIngredient[] { new(3101, 2), new(3102, 5), new(3104, 5) }),
            "first recipe uses 2 white lilies, 5 pink lilies and 5 yellow tulips");
        void Finger(int x, int y, InputTouchState state)
        {
            InputPoint p = new(Viewport.Transform.LogicalToPixels(x, y));
            Input.Dispatch(InputEvent.Touch(new(31,p,default,false,state)));
        }
        Finger(891, 640, InputTouchState.Pressed); Finger(891, 260, InputTouchState.Moved); Finger(891, 260, InputTouchState.Released);
        yield return true;
        var scrolled = Capture("flower-studio-scroll");
        Require(Changed(firstPage, scrolled, new(320,121,699,640)) > 12000 && Changed(firstPage, scrolled, new(124,121,159,640)) == 0,
            "touch drag scrolls recipes independently of the flower inventory");
        Key(KeyCode.Right); Key(KeyCode.Up);
        // After revealing recipe zero it is at the table top, without the introductory card.
        Tap(new(878, 220)); Tap(new(878, 220));
        Require(Game.InventoryCount(3201) == 1, "original half-second input lock prevents a second purchase");
        base.OnUpdate(TimeSpan.FromSeconds(.51));
        Tap(new(878, 220));
        Require(Game.InventoryCount(3201) == 2 && !Game.CanComposeBouquet(3201), "craft from exact original recipe");
        yield return true;
        var burstStart = Capture("flower-studio-bouquets");
        base.OnUpdate(TimeSpan.FromSeconds(.28));
        yield return true;
        var burstFrame = Capture("flower-studio-star");
        Require(Changed(burstStart, burstFrame, new(811,150,144,100)) > 40,
            "the iPad grouped star emitter follows the composed product row");
        base.OnUpdate(TimeSpan.FromSeconds(.51)); Tap(new(878, 220));
        yield return true; Capture("flower-studio-shortage"); Key(KeyCode.Return);
        Require(Game.InventoryCount(3201) == 2 && recipe.Materials.All(m => Game.InventoryCount(m.Id) == 0), "insufficient materials cannot issue another bouquet");
        Tap(new(54, 350)); Tap(new(204, 195));
        yield return true; Capture("flower-studio-gift"); Tap(new(612, 464));
        Require(Game.InventoryCount(3201) == 2 && Game.BouquetsForSilt.Count == 0, "cancelled gift");
        Tap(new(204, 195)); Tap(new(447, 464));
        Require(Game.InventoryCount(3201) == 1 && Game.BouquetsForSilt[3201] == 1, "single delivered gift");
        Tap(new(204, 195));
        Require(InManor && Game.SelectedConstructionId == 3201, "studio to free placement");
        var saved = Game.Save();
        var destination = (from x in Enumerable.Range(0, scene.Map.Width)
                           from y in Enumerable.Range(0, scene.Map.Height)
                           let t = new Tile(x, y)
                           where InMapView(ToScreen(t)) && !scene.Map.IsPlot(t) && !Game.IsWalkBlocked(t)
                           orderby Vector2.DistanceSquared(ToScreen(t), new(512, 450))
                           select t).First(t =>
        {
            if (!FarmGame.TryLoad(scene.Map, saved, CurrentTime, out var trial) || !trial.PlaceConstruction(t, CurrentTime)) return false;
            trial.Update(120, CurrentTime);
            return trial.GetStructureId(t) == 3201;
        });
        PlaceOnMap(destination);
        Require(Game.OwnedCount(3201) == 1 && Game.InventoryCount(3201) == 0, "map placement consumes second bouquet");
        Key((KeyCode)'V'); Tap(new(641, 446));
        yield return true;
        Tap(new(759, 51));
        yield return true;
        Capture("flower-delivery");
        byte[] persisted = Storage!.UserData.Read("manor/home.bin")!;
        Require(FarmGame.TryLoad(scene.Map, persisted, CurrentTime, out var after) && after.InventoryCount(3201) == 0 &&
            after.OwnedCount(3201) == 1 && after.BouquetsForSilt[3201] == 1, "placement and receipt persisted together");
        Key(KeyCode.Escape); Key(KeyCode.Escape); Key(KeyCode.Escape);
        Require(InManor, "return to the flower bed");
        Tap(ToScreen(bed));
        yield return true;
        Require(ChoosingSeed, "empty flower bed opens the flower picker");
        Capture("field-flower-seeds");
        for (int i = 0; FocusedFieldSeedId != 3112 && i < 50; i++) Key(KeyCode.Down);
        Require(FocusedFieldSeedId == 3112, "scroll the flower list to moonflower");
        var flowerList = (ManorListScroll)typeof(ManorApp).GetField("fieldList",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(this)!;
        float moonflowerOffset = flowerList.Offset;
        int shells = Game.BonusCurrency;
        Key(KeyCode.Return);
        Require(ChoosingSeed && Game.BonusCurrency == shells && Game.GetPlantId(bed) == 0, "premium flower confirmation charges only on acceptance");
        Tap(new(612, 462));
        Require(ChoosingSeed && Game.BonusCurrency == shells, "decline keeps the list and all shells");
        Key(KeyCode.Return);
        yield return true;
        Capture("field-premium-seed");
        Tap(new(446, 462));
        Require(Game.BonusCurrency == shells - 2, "native moonflower purchase deducts exactly two shells");
        Require(Game.GetPlantId(bed) == 3112, "plant moonflower by tapping the bed");
        var localNoon = CurrentTime.ToLocalTime().Date.AddDays(2).AddHours(12);
        testTime = new DateTimeOffset(localNoon,TimeZoneInfo.Local.GetUtcOffset(localNoon));
        yield return true;
        Require(Game.GetFlowerFrame(bed, CurrentTime) == (3112, 4), "daytime moonflower");
        testTime = testTime.AddHours(8);
        yield return true;
        Require(Game.GetFlowerFrame(bed, CurrentTime) == (3113, 4), "nighttime moonflower on the estate");
        Tap(ToScreen(bed));
        Require(Game.InventoryCount(3113) == 1 && Game.InventoryCount(3112) == 0, "mature night form collected");
        Tap(ToScreen(bed));
        Require(ChoosingSeed && moonflowerOffset > 0 && flowerList.Offset == moonflowerOffset,
            "the flower picker retains its position after planting and harvest");
        for (int i = 0; FocusedFieldSeedId != 3102 && i < 50; i++) Key(KeyCode.Up);
        Require(FocusedFieldSeedId == 3102 && flowerList.Offset == 0, "first flower seed is pink lily");
        Tap(new(802, 194));
        Tap(ToScreen(bed));
        Require(ReadingCrop, "pink lily growing information");
        int beforeQuick = Game.BonusCurrency;
        Tap(new(778, 680)); Tap(new(612, 462));
        Require(ReadingCrop && Game.BonusCurrency == beforeQuick && Game.SecondsUntilMature(bed, CurrentTime) == 50400,
            "cancel acceleration preserves the 14-hour timer");
        Tap(new(778, 680)); Tap(new(446, 462));
        Require(InManor && Game.IsFinishingCrop(bed, CurrentTime) && Game.BonusCurrency == beforeQuick - 5,
            "acceleration starts the half-second finishing animation and charges once");
        testTime = testTime.AddMilliseconds(500);
        yield return true;
        Require(InManor && Game.GetPlot(bed, CurrentTime) == CropStage.Mature && Game.BonusCurrency == beforeQuick - 5,
            "confirmed native quick-work spends five shells for a 14-hour lily");
        Console.WriteLine("D3D11 flower studio, crafting, confirmed NPC gift, placement and delivery display passed.");
    }
}
