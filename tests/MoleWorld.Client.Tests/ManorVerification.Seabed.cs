using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using System.Text.Json;
using WindEngine;

internal sealed partial class ManorVerification
{
    internal string? SeabedSession { get; init; }

    private IEnumerable<bool> VerifySeabed(bool resume)
    {
        using var art = new ManorContent(Resources);
        using var index = JsonDocument.Parse(art.Data("SeabedFrames"));
        void Frame(int[] screen, string key, int centerX, int centerY)
        {
            var f = index.RootElement.GetProperty("frames").GetProperty(key);
            var rect = new Rect(f[0].GetInt32(), f[1].GetInt32(), f[2].GetInt32(), f[3].GetInt32());
            MatchScreenArt(screen, "SeabedAtlas", centerX - rect.Width / 2, centerY - rect.Height / 2, 10, rect);
        }
        void Touch(int x, int y)
        {
            var point = new InputPoint(Viewport.Transform.LogicalToPixels(x, y));
            Input.Dispatch(InputEvent.Touch(new(9, point, default, false, InputTouchState.Pressed)));
            Input.Dispatch(InputEvent.Touch(new(9, point, default, false, InputTouchState.Released)));
        }
        void OpenEvent()
        {
            var plaque = ManorHud.UserBoardBounds;
            Touch(plaque.X + 252, plaque.Y + 114);
            Require(InActivityCenter, "real HomeEvents ribbon opened the activity centre");
            Touch(978, 384);
            Require(ActivityLeaf == "Seabed", "original right arrow opened activity 218");
        }
        string record = Path.Combine(runRoot, "seabed-wallet.txt");
        if (!resume)
        {
            PrepareResidentCampaign();
            var scene = ManorScene.Load(art.Data("Manor_home"));
            var initial = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
            Require(initial.BeginFishing() && initial.CompleteFishing(1, 400000) && initial.BeginCutFruit() &&
                initial.CompleteCutFruit(1, 0, 14000), "funded fixture earned coins and level reward shells");
            Require(initial.AddCoupons(100014, 15) && initial.AddCoupons(100005, 1) && initial.AddCoupons(100006, 1),
                "fixture owns the three original coloured and plain crystal denominations");
            Storage.UserData.Write("manor/home.bin", initial.Save());
        }
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        OpenEvent();
        yield return true;
        if (SeabedSession!.Contains("-king", StringComparison.Ordinal))
        {
            string path = Path.Combine(runRoot, "seabed-king-prize.txt");
            if (!resume)
            {
                for (int i = 0; i < 10 && Game.SeabedShellAt(0, CurrentTime).Type != 4; i++)
                {
                    Touch(333, 384); Touch(520, 464);
                    Require(Game.SeabedShellAt(0, CurrentTime).RemainingSeconds == 300, "natural dive countdown");
                    testTime = testTime.AddSeconds(301);
                    yield return true;
                }
                Require(Game.SeabedShellAt(0, CurrentTime).Type == 4, "repeated paid dives revealed the king shell");
                Capture("seabed-king-shell");
                Touch(333, 384);
                Require(Game.PendingSeabedItem != 0 && InActivityCenter, "king reward is fixed before the player picks it up");
                yield return true;
                Capture("seabed-king");
                File.WriteAllLines(path, [Game.PendingSeabedItem.ToString(), Game.OwnedCount(Game.PendingSeabedItem).ToString(),
                    Game.SeabedPearls.ToString(), Game.Coins.ToString()]);
            }
            else
            {
                int[] expected = File.ReadAllLines(path).Select(int.Parse).ToArray();
                Require(Game.PendingSeabedItem == expected[0], "same king reward survived leaving the process during the preview");
                Capture("seabed-king-reloaded");
                Touch(512, 384);
                Require(InManor && EditingObject && Game.SelectedConstructionId == expected[0], "tapping preview enters map placement");
                Key(KeyCode.Escape);
                yield return true;
                Require(Game.PendingSeabedItem == expected[0] && EditingObject, "leaving the royal gift opens the discard warning");
                Capture("seabed-king-warning");
                if (SeabedSession == "seabed-king-abandon")
                {
                    Touch(440, 464);
                    yield return true;
                    Require(InManor && !EditingObject && Game.PendingSeabedItem == 0 && Game.OwnedCount(expected[0]) == expected[1] &&
                        Game.SeabedPearls == expected[2] && FarmGame.TryLoad(Game.Map, Storage.UserData.Read("manor/home.bin")!,
                            CurrentTime, out var discarded) && discarded.PendingSeabedItem == 0, "explicitly abandon just this gift, including after reload");
                    yield break;
                }
                Touch(603, 464);
                Require(EditingObject && Game.PendingSeabedItem == expected[0], "declining abandonment preserves the exact draft");
                PlaceCurrentGift();
                Require(Game.PendingSeabedItem == 0 && Game.OwnedCount(expected[0]) == expected[1] + 1 &&
                    Game.SeabedPearls == expected[2] && Game.Coins == expected[3], "king gift is placed once with no ordinary exchange charge");
                yield return true;
                Capture("seabed-king-placed");
                Console.WriteLine($"D3D11 king gift {expected[0]} survived process restart and declined discard, then landed once.");
            }
            yield break;
        }
        if (resume)
        {
            string balances = $"{Game.Coins} {Game.BonusCurrency} {Game.SeabedPearls} {Game.OwnedCount(31178)}";
            Require(balances == File.ReadAllText(record), "second process restores placed jellyfish lamp and exact wallet");
            Require(Game.SeabedShellAt(0, CurrentTime).RemainingSeconds is > 0 and <= 300, "dug slot cooldown survives restart");
            Capture("seabed-reloaded");
            yield break;
        }
        int[] dive = Capture("seabed-entrance");
        Frame(dive, "button_rule", 378, 679);
        Frame(dive, "button_exchange", 646, 679);
        Touch(378, 679);
        yield return true;
        var rule = Capture("seabed-rules");
        Frame(rule, "title_rule", 512, 194);
        Frame(rule, "icon_seashells5", 512, 357);
        Touch(978,384);
        Require(ActivityLeaf == "Seabed", "inner modal consumes the outer arrow");
        Touch(844, 166);
        Touch(646, 679);
        yield return true;
        Frame(Capture("seabed-exchange"), "title_exchange", 512, 183);
        Touch(342, 308);
        Require(InActivityCenter && Game.PendingSeabedItem == 0, "dimmed exchange card cannot reserve a gift");
        Key(KeyCode.Escape);
        int beans = Game.Coins;
        Touch(333, 384);
        Require(Game.SeabedPearls == 1 && Game.Coins == beans - 1000, "first shell debits 1000 beans and gives one pearl");
        yield return true;
        Capture("seabed-pearl");
        Touch(520, 464);
        Touch(333, 384);
        Require(Game.SeabedPearls == 1 && Game.Coins == beans - 1000, "cooling shell blocks repeated taps");
        Touch(533, 384); Touch(520, 464);
        Touch(733, 384); Touch(520, 464);
        Touch(396, 506); Touch(520, 464);
        Require(Game.SeabedPearls == 10 && Game.CouponCount(100014) == 0 && Game.CouponCount(100005) == 0 &&
            Game.CouponCount(100006) == 0 && Game.Coins == beans - 2000, "all three native denominations pay 1/3/5 pearls");
        Touch(596, 506);
        yield return true;
        Capture("seabed-shortage");
        Key(KeyCode.Return);
        int premium = Game.BonusCurrency;
        Touch(512, 640);
        yield return true;
        Capture("seabed-refresh-quote");
        Touch(614, 465);
        Require(Game.BonusCurrency == premium && Game.SeabedShellAt(0, CurrentTime).RemainingSeconds > 0, "declined refresh is free");
        Touch(512, 640); Touch(447, 465);
        Require(Game.BonusCurrency == premium - 3 && Game.SeabedShellAt(0, CurrentTime).RemainingSeconds == 0,
            "confirmed refresh debits exactly three shells and unlocks a cooling slot");
        // Maintain a running timer for the second process using an ordinary bean shell.
        var slot = Game.SeabedShellAt(0, CurrentTime);
        if (slot.Type == 4)
        {
            Touch(333, 384);
            Require(Game.PendingSeabedItem != 0, "king awards one concrete decoration");
            yield return true;
            Capture("seabed-king");
            Touch(512, 384);
            PlaceCurrentGift();
            Tap(new(942, 722));
            OpenEvent();
        }
        Touch(333, 384); Touch(520, 464);
        Require(Game.SeabedPearls == 11 && Game.SeabedShellAt(0, CurrentTime).RemainingSeconds == 300,
            "fresh slot earns its own pearl and begins its own five-minute countdown");
        Touch(646, 679);
        for (int i = 0; i < 6; i++) yield return true;
        Capture("seabed-earned-exchange");
        int owned = Game.OwnedCount(31178);
        Touch(342, 308);
        Require(InManor && EditingObject && Game.PendingSeabedItem == 31178 && Game.SeabedPearls == 11,
            "choosing an earned card reserves it until real map confirmation");
        Key(KeyCode.Escape);
        Require(Game.PendingSeabedItem == 0 && Game.OwnedCount(31178) == owned && Game.SeabedPearls == 11,
            "leaving ordinary exchange placement keeps the pearls and creates no decoration");
        OpenEvent();
        Touch(646, 679); Touch(342, 308);
        yield return true;
        Capture("seabed-placement");
        PlaceCurrentGift();
        Require(Game.OwnedCount(31178) == owned + 1 && Game.SeabedPearls == 1 && Game.PendingSeabedItem == 0,
            "a legal placement spends its ten pearls once");
        yield return true;
        Capture("seabed-placed");
        File.WriteAllText(record, $"{Game.Coins} {Game.BonusCurrency} {Game.SeabedPearls} {Game.OwnedCount(31178)}");
        Console.WriteLine("D3D11 activity 218 navigation, rule art, exchange art, five slots, currencies, cooldown, refresh and placement passed.");

        void PlaceCurrentGift()
        {
            var cell = (from x in Enumerable.Range(0, Game.Map.Width)
                        from y in Enumerable.Range(0, Game.Map.Height) let tile = new Tile(x, y)
                        where InMapView(ToScreen(tile)) && Game.CanPreviewPlacement(null, tile, Game.PendingSeabedItem, false, false)
                        orderby System.Numerics.Vector2.DistanceSquared(ToScreen(tile), new(512, 450))
                        select tile).First();
            PlaceOnMap(cell);
        }
    }
}
