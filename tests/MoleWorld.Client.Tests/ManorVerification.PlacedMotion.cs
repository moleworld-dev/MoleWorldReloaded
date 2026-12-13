using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool PlacedMotionSession { get; init; }

    private IEnumerable<bool> VerifyPlacedMotion()
    {
        frameClockPaused = true;
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        if (InMainQuestDialog) Tap(new(893, 703));
        base.OnUpdate(TimeSpan.Zero);
        yield return true;
        Require(InManor, "closed the opening task before checking placement");
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var house = Game.Map.Plots.Single(t => Game.GetStructureId(t) == 6001);
        Vector2 HouseFoot() => ToScreen(house) + scene.BedFoot(house) - scene.Center(house);
        // Stay above the bobbing spinach flag, which can obscure the worker's feet.
        static Rect Worker(Vector2 foot) => new((int)foot.X + 19, (int)foot.Y - 89, 42, 24);
        static Rect Roof(Vector2 foot) => new((int)foot.X - 26, (int)foot.Y - 178, 48, 46);
        var houseFoot = HouseFoot();
        var first = Capture("house-a");
        var spinach = Game.Map.Plots.Single(t=>Game.GetPlantId(t)==FarmGame.SpinachId);
        var badgeA = CropFlagAt(spinach);
        base.OnUpdate(TimeSpan.FromSeconds(.28));
        yield return true;
        var second = Capture("house-b");
        var badgeB = CropFlagAt(spinach);
        var secondHouseFoot = HouseFoot();
        int moving = Changed(first,second,Worker(houseFoot)), stationary = Changed(first,second,Roof(houseFoot));
        Require(moving > 35 && stationary < 5, $"6001 worker and roof pixels: {moving}, {stationary}");

        const int flag = 22023; // Level-one, ordinary-currency blue carp flag; absent from both fixed maps.
        var saved = Game.Save();
        Require(Game.SelectConstruction(flag), "select blue carp flag");
        var options = from x in Enumerable.Range(0,Game.Map.Width) from y in Enumerable.Range(0,Game.Map.Height)
                      let t = new Tile(x,y) let p = ToScreen(t)
                      where p.X > 560 && p.X < 755 && p.Y > 385 && p.Y < 565 && !Game.Map.IsPlot(t)
                      orderby Math.Abs(p.X-685)+Math.Abs(p.Y-480)
                      select t;
        var site = options.First(t => FarmGame.TryLoad(Game.Map,saved,CurrentTime,out var copy) &&
            copy.SelectConstruction(flag) && copy.PlaceConstruction(t,CurrentTime));
        Require(Game.PlaceConstruction(site,CurrentTime), "place purchased carp flag");
        for (int i=0;i<80 && Game.GetLand(site)!=LandStage.Ready;i++) base.OnUpdate(TimeSpan.FromSeconds(.2));
        Require(Game.GetStructureId(site)==flag && Game.GetLand(site)==LandStage.Ready, "carp flag is ready");
        // Let the purchase price and XP clear before comparing the fabric itself.
        base.OnUpdate(TimeSpan.FromSeconds(3.1));
        yield return true;
        var flagFoot = ToScreen(site)+new Vector2(0,15);
        var left = (int)flagFoot.X-55; var top = (int)flagFoot.Y-106;
        Rect waving = new(left,top,112,78);
        var unfurled = Capture("flag-a");
        base.OnUpdate(TimeSpan.FromSeconds(.28));
        yield return true;
        var folded = Capture("flag-b");
        var secondFlagFoot = ToScreen(site)+new Vector2(0,15);
        Require(Changed(unfurled,folded,waving)>40, "newly placed flag changes pose");
        var afterPurchase = Game.Save();
        var flippedSite = options.First(t => t != site && FarmGame.TryLoad(Game.Map,afterPurchase,CurrentTime,out var copy) &&
            copy.EditStructure(site,t,true,CurrentTime));
        Key((KeyCode)'E');
        Tap(ToScreen(site));
        Require(EditingObject, "newly placed moving object remains selectable");
        TapEditTool(1);
        DragBuilding(site,flippedSite);
        yield return true;
        Capture("flag-edit-flipped");
        var editFoot = ToScreen(flippedSite)+new Vector2(0,15);
        TapEditTool(0);
        Require(Game.IsFlipped(flippedSite) && Game.GetStructureId(flippedSite)==flag && Game.GetStructureId(site)==0,
            "confirm moved and flipped placement");
        Key(KeyCode.Escape);
        yield return true;
        Capture("flag-committed-flipped");
        var flippedFoot = ToScreen(flippedSite)+new Vector2(0,15);
        File.WriteAllLines(Path.Combine(images,"anchors.txt"),[
            FormattableString.Invariant($"house-a 6001 {houseFoot.X} {houseFoot.Y} 0"),
            FormattableString.Invariant($"house-b 6001 {secondHouseFoot.X} {secondHouseFoot.Y} 0"),
            FormattableString.Invariant($"flag-a 22023 {flagFoot.X} {flagFoot.Y} 0"),
            FormattableString.Invariant($"flag-b 22023 {secondFlagFoot.X} {secondFlagFoot.Y} 0"),
            FormattableString.Invariant($"flag-edit-flipped 22023 {editFoot.X} {editFoot.Y} 1"),
            FormattableString.Invariant($"flag-committed-flipped 22023 {flippedFoot.X} {flippedFoot.Y} 1")]);
        File.WriteAllLines(Path.Combine(images,"foreground.txt"),[
            $"house-a {badgeA.X} {badgeA.Y} {badgeA.Width} {badgeA.Height}",
            $"house-b {badgeB.X} {badgeB.Y} {badgeB.Width} {badgeB.Height}"]);
        Console.WriteLine($"D3D11 placed-motion: {moving} changed worker pixels and {stationary} roof pixels; "
            + "purchased a waving 22023, selected its footprint, flipped and confirmed.");

        // Lele's copy of the starter home stores the drinks shop in the plot layer.
        Tap(new(81, 710));
        Tap(new(201, 515));
        Tap(new(341, 148));
        Tap(new(540, 673));
        yield return true;
        Require(GuestWaterTowerPoint.HasValue, "entered Lele's estate");
        var guestFoot = scene.BedFoot(house) - GuestVisitCamera;
        var before = Capture("visit-house-a");
        base.OnUpdate(TimeSpan.FromSeconds(.28));
        yield return true;
        var after = Capture("visit-house-b");
        int staff = Changed(before, after, Worker(guestFoot)), body = Changed(before, after, Roof(guestFoot));
        Require(staff == moving && body < 5, $"visited 6001 worker and roof pixels: {staff}, {body}");
        // The broom flag can cover the chimney. Check the upgraded house below it.
        var residence = scene.InitialObjects.Single(o => o.Id == 5001);
        var upgraded = art.Catalog.Structure(residence.Id, residence.BuildingState - 4)!.Value;
        var houseBase = scene.BedFoot(residence.Site) - GuestVisitCamera;
        var facade = upgraded.Source;
        facade.Y += facade.Height - 75;
        facade.Height = 75;
        MatchScreenArt(after, upgraded.Id, (int)houseBase.X - facade.Width / 2, (int)houseBase.Y - facade.Height, 5, facade);
        ExitSiltEstate();

        // The mirrored fortune house uses a full sprite in both seasonal object layers.
        foreach (bool winter in new[] { false, true })
        {
            foreach (bool frame in EnterSiltEstate(winter)) yield return frame;
            var season = ManorScene.Load(art.Data(winter ? "Manor_winter_scene" : "Manor_scene"));
            var shop = season.Objects.Single(s => s.ObjectId == 6012);
            var bounds = shop.Bounds;
            foreach (bool frame in PanToSweepRoom(new(bounds.X + 86, bounds.Y + 122))) yield return frame;
            int shopX = bounds.X - (int)GuestVisitCamera.X, shopY = bounds.Y - (int)GuestVisitCamera.Y;
            var window = new Rect(shopX + (shop.Flip ? bounds.Width - 139 : 99), shopY + 122, 40, 40);
            var start = ReadFrame();
            base.OnUpdate(TimeSpan.FromSeconds(.375));
            yield return true;
            int changes = Changed(start, ReadFrame(), window);
            Require(changes > 100, $"6012 animation during winter={winter} visit: {changes} changed pixels");
            ExitSiltEstate();
        }
    }
}
