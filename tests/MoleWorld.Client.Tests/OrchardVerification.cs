using WindEngine.App;
using WindEngine.Graphics.Drawing;
using System.Runtime.InteropServices;
using MoleWorld.Client;
using MoleWorld.Simulation;
using StbImageWriteSharp;
using WindEngine;
using WindEngine.Resources;
using Vector2 = System.Numerics.Vector2;

internal sealed class OrchardVerification(AppHostServices services, string images) : ManorApp(services)
{
    private static readonly Tile House = new(43, 25), Nursery = new(49, 25);
    private DateTimeOffset clock = new(new DateTime(2026, 6, 8, 12, 0, 0, DateTimeKind.Local));
    private IEnumerator<bool>? steps;
    private int frames;
    internal bool Completed { get; private set; }
    protected override DateTimeOffset CurrentTime => clock;

    protected override void OnInitialize()
    {
        Storage!.UserData.Write("manor/estate.bin", [0]);
        base.OnInitialize();
        RunWhenInactive = true;
        using var source = Resources.Get<BinaryResource>(new("mole", "Manor_scene")).Load();
        var map = ManorScene.Load(source.Value.Bytes.ToArray()).Map;
        var farm = FarmGame.CreateEstate(map, clock, [new(House, 6013, 0, 0, 0), new(Nursery, 1010, 1103, 0, 129601)]);
        Require(farm.BeginFishing() && farm.CompleteFishing(1, 1_000_000) && farm.Level >= 23, "late-game fixture");
        Storage.UserData.Write("manor/world.bin", farm.Save());
    }

    protected override void OnDraw(DrawingContext graphics, double interpolation)
    {
        base.OnDraw(graphics, interpolation);
        if (++frames > 1000) throw new TimeoutException("Orchard input test timed out.");
        steps ??= Play().GetEnumerator();
        if (steps.MoveNext()) return;
        Completed = true;
        RequestExit();
    }

    private IEnumerable<bool> Play()
    {
        Tap(new(512, 686));
        yield return true;
        Require(InManor && Game.GetPlot(Nursery, clock) == CropStage.Mature, "live nursery");
        PanToNursery();
        yield return true;
        Capture("orchard-ripe");
        int startingCoins = Game.Coins;
        const int appleIncome = 627; // 560 base coins at the level-24 fixture's 1.12 membership rate.
        var flag = CropFlagAt(Nursery);
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        Require(Game.InventoryCount(1103) == 3 && Game.Coins == startingCoins + appleIncome,
            $"one harvest must give three apples and {appleIncome} coins (received {Game.InventoryCount(1103)}, {Game.Coins - startingCoins})");
        Tap(ToScreen(Nursery));
        yield return true;
        Require(ChoosingSeed && FocusedFieldSeedId == 1101 && Game.Coins == startingCoins + appleIncome, "empty nursery opens the fruit picker on banana without charging");
        Capture("orchard-fruit-seeds");
        Tap(new(802, 194));
        Require(Game.GetPlantId(Nursery) == 1101 && Game.Coins == startingCoins + appleIncome - 500, "banana must cost 500 coins");
        clock = DateTimeOffset.FromUnixTimeMilliseconds(Game.FieldWorkers[Nursery].GrowsAt);
        base.OnUpdate(TimeSpan.FromSeconds(.1));
        Require(Game.GetPlot(Nursery, clock) == CropStage.Watered && Game.SecondsUntilMature(Nursery, clock) == 43200, "automatic orchard resident, 12-hour price and timer");
        clock = clock.AddSeconds(21599);
        yield return true;
        var growing = Reload();
        Require(growing.GetPlantId(Nursery) == 1101 && growing.SecondsUntilMature(Nursery, clock) == 21601, "growing tree reload");
        clock = clock.AddSeconds(21601);
        yield return true;
        Tap(ToScreen(Nursery));
        Require(Game.InventoryCount(1101) == 3 && Game.GetPlantId(Nursery) == 0, "banana harvest");
        Tap(ToScreen(House));
        yield return true;
        Require(!InManor && Game.InventoryCount(1101) == 8 && Game.InventoryCount(1102) == 5 &&
            Game.InventoryCount(1105) == 5, "first candy house visit supplies three gifts");
        Capture("candy-first-gift");
        Tap(new(520, 464));
        yield return true;
        Capture("candy-kitchen");
        Tap(new(101, 190)); Tap(new(979, 42));
        Require(InManor && Game.InventoryCount(1101) == 8 && Game.InventoryCount(1105) == 5,
            "closing a trial returns its fruit");
        Tap(ToScreen(House));
        Require(!InManor && Game.InventoryCount(1102) == 5, "reopening does not repeat the gift");
        Tap(new(101, 190));
        // Scroll the four-row stock down to the pear before selecting the second trial ingredient.
        var scales = Render.ScreenScales;
        InputPoint shelfPoint = new(scales.TransX + 101 * scales.ScaleRatioX, scales.TransY + 660 * scales.ScaleRatioY);
        Input.Dispatch(InputEvent.Mouse(new(shelfPoint, InputButtonState.Released, InputButtonState.Released, -240)));
        Input.Dispatch(InputEvent.Mouse(new(shelfPoint, InputButtonState.Pressed, InputButtonState.Released, -240)));
        Input.Dispatch(InputEvent.Mouse(new(shelfPoint, InputButtonState.Released, InputButtonState.Released, -240)));
        Tap(new(651, 524)); // Abby requires the cancellation step first.
        Require(!Game.CandyGuideComplete && Game.CandyCount(1201) == 0, "trial mix cannot spend the practice fruit");
        yield return true;
        Capture("candy-trial");
        Tap(new(516, 663));
        Tap(new(101, 190)); Tap(new(101, 370));
        yield return true;
        Capture("candy-ready");
        Tap(new(651, 524));
        Tap(new(651, 524));
        Tap(new(979, 42));
        yield return true;
        Require(Game.CandyGuideComplete && Game.CandyCount(1201) == 1 && Game.InventoryCount(1101) == 3 &&
            Game.InventoryCount(1102) == 0 && Game.InventoryCount(1105) == 5, "banana and pineapple charged once, five pears returned");
        Require(!InManor && FarmGame.TryLoad(Game.Map, Storage!.UserData.Read("manor/world.bin")!,
                clock, out var mixingSave) && mixingSave.CandyCount(1201) == 1 &&
            mixingSave.InventoryCount(1101) == 3 && mixingSave.InventoryCount(1105) == 5,
            "in-flight composition saved the ingredient debit and the candy together on disk");
        Capture("candy-mixing");
        for (int i = 0; i < 31; i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
        yield return true;
        Capture("candy-dispense");
        for (int i = 0; i < 23; i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
        yield return true;
        Capture("candy-house");
        Tap(new(915, 187));
        yield return true;
        Require(InManor, "candy placement input");
        var spot = (from x in Enumerable.Range(0, Game.Map.Width) from y in Enumerable.Range(0, Game.Map.Height)
                    let tile = new Tile(x, y) let screen = ToScreen(tile)
                    where screen.X is > 80 and < 940 && screen.Y is > 180 and < 650 && Game.CanPlaceCandy(1201, tile)
                    where PreviewTile is {} preview && Vector2.Distance(screen, ToScreen(preview)) > 160
                        && Game.PathToCandy(Game.Map.Spawn, tile) != null
                    orderby Vector2.DistanceSquared(screen, new(512, 450))
                    select tile).First();
        Tap(ToScreen(spot));
        yield return true;
        Require(PreviewTile == spot && Game.CandyCount(1201) == 1 && !Game.CandyDrops.ContainsKey(spot),
            $"the preview holds the candy on the shelf at {spot} (preview {PreviewTile})");
        var confirm = EditToolRect(0);
        Tap(new(confirm.X + confirm.Width / 2, confirm.Y + confirm.Height / 2));
        yield return true;
        var dropped = Reload();
        Require(dropped.CandyCount(1201) == 0 && dropped.CandyDrops.TryGetValue(spot, out var loose) && !loose.Eaten,
            $"dropped candy and deducted inventory must survive reload (shelf {dropped.CandyCount(1201)}, waiting {dropped.WaitingCandies.ContainsKey(spot)}, in transit {dropped.CandyDrops.ContainsKey(spot)}, {Game.Status})");
        int xp = Game.Experience;
        clock = DateTimeOffset.FromUnixTimeMilliseconds(dropped.CandyDrops[spot].EatsAt).AddSeconds(1);
        base.OnUpdate(TimeSpan.FromSeconds(.1));
        yield return true;
        Require(Game.Experience == xp + 1000 && Game.CandyForms.Any(f => f.Id == 1301), "resident consumed penguin candy");
        Capture("candy-penguin");
        var eaten = Reload();
        Require(eaten.CandyGuideComplete && eaten.Experience == Game.Experience && eaten.CandyForms.Any(f => f.Id == 1301), "eaten candy reload");
        clock = clock.AddHours(7);
        base.OnUpdate(TimeSpan.FromSeconds(.1));
        yield return true;
        Require(Game.CandyDrops.Count == 0 && Game.CandyForms.Count == 0 && Game.Experience == xp + 1000, "expired transformation must not grant XP twice");
        VerifyQuestTriggers(Game.Map);
        VerifyCandyTrees(Game.Map);
        Console.WriteLine("D3D11 orchard: nursery harvest, priced seed, 12h growth, 3-fruit yield, candy machine, map placement, transformation and reload passed.");
    }

    private void VerifyQuestTriggers(FarmMap map)
    {
        // Jump to independent late-game quest fixtures. Each assertion exercises
        // the public action that the player actually uses and a normal save.
        static void SetQuest(FarmGame farm, int id, int progress = 0)
        {
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(farm, id);
            typeof(FarmGame).GetProperty(nameof(FarmGame.QuestProgress))!.SetValue(farm, progress);
        }
        foreach (var (quest, fruit) in new[] { (285, 1102), (286, 1105), (300, 1101) })
        {
            var farm = FarmGame.CreateEstate(map, clock, [new(Nursery, 1010, fruit, 0, 129601)]);
            Require(farm.BeginFishing() && farm.CompleteFishing(1, 500_000_000), "quest fixture level");
            SetQuest(farm, quest);
            Require(farm.FinishField(Nursery, clock), "harvest the ripe nursery");
            Require(farm.QuestProgress == 1 && farm.InventoryCount(fruit) == 3,
                $"quest {quest}: {farm.ActiveQuest?.Action}, level {farm.Level}/{farm.ActiveQuest?.TakeLevel}, progress {farm.QuestProgress}, fruit {farm.InventoryCount(fruit)}, {farm.Status}");
            Require(FarmGame.TryLoad(map, farm.Save(), clock, out var restored) && restored.QuestProgress == 1,
                $"quest {quest} save");
        }
        var candyFarm = FarmGame.CreateEstate(map, clock, [new(House, 6013, 0, 0, 0)]);
        candyFarm.BeginFishing(); candyFarm.CompleteFishing(1, 500_000_000);
        Require(candyFarm.EnterCandyHouse(), "candy quest kitchen");
        var shelf = (Dictionary<int, int>)typeof(FarmGame).GetField("candies",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(candyFarm)!;
        shelf[1204] = 1; shelf[1205] = 1;
        SetQuest(candyFarm, 283);
        Require(candyFarm.PlaceWaitingCandy(1204, map.Spawn, clock) && candyFarm.CanClaimQuest, "quest 283 candy placement");
        Require(!candyFarm.PlaceWaitingCandy(1204, map.Spawn, clock), "one candy cannot be placed twice");
        SetQuest(candyFarm, 319, 1);
        Require(candyFarm.ClaimQuest() && candyFarm.ActiveQuestId == 320 && !candyFarm.CanClaimQuest,
            "stored cheering candy waits for placement in quest 320");
        Require(candyFarm.PlaceWaitingCandy(1205, FarmMap.Neighbor(map.Spawn, -1, 0), clock) && candyFarm.CanClaimQuest,
            "placing the cheering candy credits quest 320");
        SetQuest(candyFarm, 345);
        Require(candyFarm.MixCandy([1101, 1102]) == 1201, "first recipe");
        var fruitStock = (Dictionary<int, int>)typeof(FarmGame).GetField("produce",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(candyFarm)!;
        for (int fruit = 1101; fruit <= 1106; fruit++) fruitStock[fruit] = 5;
        Require(candyFarm.MixCandy([1101, 1101]) == 0 && fruitStock[1101] == 5, "recipe rejects duplicate fruit before charging");
        int ordinary = candyFarm.MixCandy([1101, 1102, 1103, 1104, 1105, 1106]);
        Require(ordinary is >= 1201 and <= 1208 && fruitStock.Count == 0, "six-fruit recipe and top score bracket");
        candyFarm.Update(0, clock.AddHours(7));
        Require(candyFarm.PlaceWaitingCandy(1201, FarmMap.Neighbor(map.Spawn, 1, 1), clock.AddHours(7)) && candyFarm.CanClaimQuest,
            "quest 345 accepts freshly made candy");
        Console.WriteLine("Orchard campaign triggers: 283, 285, 286, 300, 320 and 345 passed.");
    }

    private void VerifyCandyTrees(FarmMap map)
    {
        foreach (int id in new[] { 16381, 16421, 16422 })
        {
            var farm = new FarmGame(map, clock);
            typeof(FarmGame).GetProperty(nameof(FarmGame.BonusCurrency))!.SetValue(farm, 40);
            typeof(FarmGame).GetProperty(nameof(FarmGame.Coins))!.SetValue(farm, 8000);
            Require(farm.SelectConstruction(id) && farm.PlaceConstruction(Nursery, clock), "plant decorative candy tree " + id);
            farm.Update(0, clock);
            Require(farm.OwnedCount(id) == 1, "installed candy tree");
            if (id == 16422)
            {
                Require(farm.GetProduction(Nursery, clock) == null, "gold-priced decorative tree has no periodic yield");
                continue;
            }
            Require(farm.GetProduction(Nursery, clock) is { IntervalSeconds: 43200, RemainingSeconds: 0, Experience: 50 },
                "new premium candy tree comes ready to harvest");
            int before = farm.Experience;
            Require(farm.TryCollectProduction(Nursery, clock), "pick decorative tree");
            Require(farm.Experience == before + 50 && !farm.IsProductionReady(Nursery, clock.AddSeconds(43199)) &&
                farm.IsProductionReady(Nursery, clock.AddHours(12)), "12-hour decoration cooldown");
        }
        Console.WriteLine("Decorative candy trees 16381, 16421 and 16422 passed.");
    }

    private FarmGame Reload()
    {
        Require(FarmGame.TryLoad(Game.Map, Game.Save(), clock, out var restored), "orchard save");
        return restored;
    }

    private void Tap(Vector2 logical)
    {
        var s = Render.ScreenScales;
        InputPoint p = new(s.TransX + logical.X * s.ScaleRatioX, s.TransY + logical.Y * s.ScaleRatioY);
        Input.Dispatch(InputEvent.Mouse(new(p, InputButtonState.Pressed, InputButtonState.Released, 0)));
        Input.Dispatch(InputEvent.Mouse(new(p, InputButtonState.Released, InputButtonState.Released, 0)));
    }

    private void PanToNursery()
    {
        var scales = Render.ScreenScales;
        void Mouse(Vector2 p, InputButtonState state) => Input.Dispatch(InputEvent.Mouse(new(
            new(scales.TransX + p.X * scales.ScaleRatioX, scales.TransY + p.Y * scales.ScaleRatioY),
            state, InputButtonState.Released, 0)));
        for (int i = 0; i < 12; i++)
        {
            Vector2 delta = Vector2.Clamp(ToScreen(Nursery) - new Vector2(590, 425), new(-350, -160), new(350, 160));
            if (delta.LengthSquared() < 1) break;
            Vector2 start = new(500, 440);
            Mouse(start, InputButtonState.Pressed);
            Mouse(start - delta, InputButtonState.Pressed);
            Mouse(start - delta, InputButtonState.Released);
        }
        Require(IsMapFocusVisible(ToScreen(Nursery)) && IsMapFocusVisible(ToScreen(House)), "pan to the nursery and candy house");
    }

    private void Capture(string name)
    {
        var pixels = new int[Width * Height];
        Render.GraphicsDriver.GetImageData(FrameImage, pixels);
        Require(pixels.Distinct().Take(800).Count() == 800, name);
        Directory.CreateDirectory(images);
        using var file = File.Create(Path.Combine(images, name + ".png"));
        new ImageWriter().WritePng(MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray(), Width, Height,
            ColorComponents.RedGreenBlueAlpha, file);
    }

    private static void Require(bool okay, string step)
    {
        if (!okay) throw new InvalidOperationException("Orchard verification failed: " + step);
    }
}
