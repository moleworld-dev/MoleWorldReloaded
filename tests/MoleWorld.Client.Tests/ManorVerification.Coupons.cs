using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? CouponSession { get; init; }

    private IEnumerable<bool> VerifyCouponExchange(bool resume)
    {
        // Both hit testing and drawing use this position, including the hold after the final bounce.
        foreach (var (start, duration, x, height) in new[] { (0, 800, 0, 48), (800, 400, 32, 24), (1200, 200, 48, 12) })
        for (int i = 0; i <= duration; i++)
        {
            var p = CouponOffset((start + i) / 1000f);
            float t = (float)i / duration;
            Require(Math.Abs(p.X - x - i * .04f) < .001 && Math.Abs(p.Y + 4 * height * t * (1 - t)) < .001,
                "The three coupon arcs retain their original positions.");
        }
        Require(CouponOffset(-1) == System.Numerics.Vector2.Zero && CouponOffset(5) == new System.Numerics.Vector2(56, 0),
            "The drop rests before and after bouncing.");
        const int ram = 14295, plain = 100014, orange = 100005, redBud = 100001;
        const string saveKey = "manor/home.bin";
        void Touch(int x, int y)
        {
            var point = new InputPoint(Viewport.Transform.LogicalToPixels(x, y));
            Input.Dispatch(InputEvent.Touch(new(12, point, default, false, InputTouchState.Pressed)));
            Input.Dispatch(InputEvent.Touch(new(12, point, default, false, InputTouchState.Released)));
        }

        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var bed = scene.InitialObjects.Single(o => o.Id == FarmGame.LandId).Site;
        string record = Path.Combine(runRoot, "coupon-balance.txt");
        var firstOffer = ManorCoupons.Offers[0];
        Require(firstOffer.RewardId == ram && firstOffer.Quantity == 1 &&
            firstOffer.Costs.OrderBy(c => c.Id).SequenceEqual(new CouponCost[] { new(orange, 1), new(plain, 2) }),
            "the first recipe is one orange Ram for one orange crystal and two plain jades");
        if (!resume)
        {
            PrepareResidentCampaign();
            typeof(ManorApp).GetMethod("LoadCampaign", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic)!.Invoke(this, null);
            var flower = ManorCatalog.Default.FindItem(3101)!;
            var original = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects.Select(o =>
                o.Site == bed ? o with { Id = 2001, Crop = flower.Id, AgeSeconds = flower.BuildSeconds } : o));
            SetFixtureBalance(original, experience: 367000);
            original.UpdateAchievements(0);
            foreach (var medal in ManorAchievements.All) original.ReadAchievement(medal.Id);
            SetFixtureBalance(original, experience: 367000, shells: 12);
            Require(original.AddCoupons(plain, 1) && original.AddCoupons(orange, 1), "stock one jade and one orange crystal before harvesting");
            Storage!.UserData.Write(saveKey, original.Save());
        }
        EnterWithPrimaryTouch();
        yield return true;

        void CheckRamPixels(int key, string name)
        {
            var foot = PetScreenPosition(key) ?? throw new InvalidOperationException("The orange Ram was not instantiated as a manor actor.");
            MatchActorFrame(art, Capture(name), foot, "Scenery_pet_mainvillageMotion", "Scenery_pet_mainvillage", [2]);
        }
        void OpenIllustrations()
        {
            Touch(370, 40);
            Require(InCouponCenter, "touching the ribbon opens the Ram Home illustrations");
        }
        void OpenOffer() => Touch(160, 174);
        void ExchangeFirst() => Touch(868, 322);

        if (resume)
        {
            int[] expected = File.ReadAllLines(record).Select(int.Parse).ToArray();
            Require(InManor && Game.ActivePets.Count == 1 && Game.ActivePets[0] is { Id: ram } restored && restored.Key == expected[0] &&
                Game.Coins == expected[1] && Game.BonusCurrency == expected[2] && Game.Experience == expected[3] &&
                Game.CouponCount(plain) == 0 && Game.CouponCount(redBud) == expected[4] && Game.CouponCount(orange) == 0,
                "the cold process restores the same Ram and debited materials exactly once");
            PanManorTo(Game.ActivePets[0].Site, new(512, 430)); yield return true;
            CheckRamPixels(expected[0], "07-orange-ram-cold-window");
            OpenIllustrations(); OpenOffer(); ExchangeFirst(); yield return true;
            MatchScreenArt(Capture("08-cold-shortage"), "TravelConfirm", 459, 438, 8);
            Require(Game.ActivePets.Count == 1 && Game.CouponCount(plain) == 0 && Game.BonusCurrency == expected[2],
                "retrying with short materials after reopening cannot duplicate the Ram");
            Touch(520, 464); Touch(978, 43);
            Require(InManor && Game.ActivePets.Count == 1, "closing the illustrated exchange retains the original actor");
            Console.WriteLine($"Second D3D11 process restored one orange Ram #{expected[0]}, no pending payout, and a rejected short exchange.");
            yield break;
        }
        Require(InManor && Game.GetPlot(bed, CurrentTime) == CropStage.Mature && Game.CouponCount(plain) == 1 &&
            Game.ActivePets.Count == 0, "the estate begins with a mature lily and is one jade short");

        OpenIllustrations(); OpenOffer();
        int initialShells = Game.BonusCurrency, initialBeans = Game.Coins, initialXp = Game.Experience;
        ExchangeFirst(); yield return true;
        MatchScreenArt(Capture("01-insufficient-materials"), "TravelConfirm", 459, 438, 8);
        Require(Game.ActivePets.Count == 0 && Game.CouponCount(plain) == 1 && Game.CouponCount(orange) == 1 &&
            Game.Coins == initialBeans && Game.BonusCurrency == initialShells && Game.Experience == initialXp,
            "one missing jade cannot spend either ingredient or any currency");
        Touch(520, 464); Touch(978, 43);
        Tap(ToScreen(bed)); yield return true;
        Require(Game.CouponCount(plain) == 2 && Game.GetPlantId(bed) == 0 && Game.CouponCount(redBud) is 0 or 1 && Game.CouponCount(orange) == 1,
            "harvesting the mature lily provides the second required plain jade");
        Capture("02-lily-harvest");

        OpenIllustrations(); yield return true;
        int[] collection = Capture("03-ram-illustrations");
        foreach (var (id, coupon, center) in new[] { (3116, "100024", 432), (3117, "100025", 591) })
        {
            var source = art.CouponRegions[coupon];
            MatchScreenArt(collection, "CouponAtlas", center - source.Width / 2, 683 - source.Height / 2, 8, source);
            Require(art.Catalog.World(id) == null && !Game.CanSelectPlant(id), "an archived illustration is not a plantable seed");
        }
        Touch(432, 695); yield return true;
        Require(Changed(collection, Capture("03a-archived-kite"), new(437, 486, 180, 250)) > 5000,
            "tapping the archived kite opens its historical description");
        Key(KeyCode.Escape); Key(KeyCode.Right); Key(KeyCode.Return); yield return true;
        Require(Changed(collection, Capture("03b-archived-mugwort"), new(408, 486, 180, 250)) > 5000 &&
            !Game.AddCoupons(100024, 1) && !Game.AddCoupons(100025, 1),
            "keyboard navigation opens the archived mugwort description without enabling old coupon balances");
        Key(KeyCode.Escape);
        Touch(115, 292); yield return true;
        Require(Changed(collection, Capture("04-illustrated-red-bud"), new(50, 200, 350, 325)) > 5000,
            "touching a material opens its plant description");
        Key(KeyCode.Escape); OpenOffer(); yield return true;
        int[] offerRows = Capture("05-orange-ram-offer");
        Touch(112, 310); yield return true;
        Require(Changed(offerRows, ReadFrame(), new(50, 225, 350, 300)) > 5000,
            "touching the recipe's material opens the corresponding source description");
        Key(KeyCode.Escape);

        int coins = Game.Coins, shells = Game.BonusCurrency, xp = Game.Experience, buds = Game.CouponCount(redBud);
        ExchangeFirst();
        Require(InCouponCenter && Game.ActivePets.Count == 1 && Game.ActivePets[0].Id == ram &&
            Game.CouponCount(plain) == 0 && Game.CouponCount(orange) == 0 && Game.CouponCount(redBud) == buds &&
            Game.Coins == coins && Game.BonusCurrency == shells && Game.Experience == xp + 1000, "the first exchange delivers one pet and charges only the two materials");
        ManorPet pet = Game.ActivePets[0];
        Require(FarmGame.TryLoad(Game.Map, Storage!.UserData.Read(saveKey)!, CurrentTime, out var saved) &&
            saved.ActivePets.SequenceEqual([pet]) && saved.CouponCount(plain) == 0 && saved.CouponCount(orange) == 0 && saved.CouponCount(redBud) == buds &&
            saved.Coins == coins && saved.BonusCurrency == shells && saved.Experience == xp + 1000, "the success prompt follows one atomic wallet and pet save");
        yield return true;
        MatchScreenArt(Capture("06-exchanged-before-confirm"), "TravelConfirm", 459, 438, 8);
        Touch(520, 464); yield return true;
        Require(InManor && !EditingObject && Game.ActivePets.SequenceEqual([pet]), "confirm returns to the manor without placement or a second pet");
        CheckRamPixels(pet.Key, "06a-orange-ram-in-manor");
        File.WriteAllLines(record, [pet.Key.ToString(), Game.Coins.ToString(), Game.BonusCurrency.ToString(),
            Game.Experience.ToString(), Game.CouponCount(redBud).ToString()]);
        Console.WriteLine($"First D3D11 process: shortage leaves the wallet unchanged, a real lily completes the recipe, and orange Ram #{pet.Key} appears after confirmation. {shells} shells stay unchanged.");
    }
}
