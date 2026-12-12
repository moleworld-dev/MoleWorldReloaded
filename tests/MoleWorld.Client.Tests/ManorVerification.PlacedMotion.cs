using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool PlacedMotionSession { get; init; }

    private IEnumerable<bool> VerifyPlacedMotion()
    {
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        var house = Game.Map.Plots.Single(t => Game.GetStructureId(t) == 6001);
        var houseFoot = ToScreen(house) + new Vector2(0,45); // home.json's managed building anchor
        var worker = new Rect((int)houseFoot.X + 19,(int)houseFoot.Y - 89,42,70);
        var roof = new Rect((int)houseFoot.X - 36,(int)houseFoot.Y - 178,58,46);
        var first = Capture("house-a");
        var spinach = Game.Map.Plots.Single(t=>Game.GetPlantId(t)==FarmGame.SpinachId);
        var badgeA = CropFlagAt(spinach);
        base.OnUpdate(TimeSpan.FromSeconds(.28));
        yield return true;
        var second = Capture("house-b");
        var badgeB = CropFlagAt(spinach);
        var secondHouseFoot = ToScreen(house) + new Vector2(0,45);
        int moving = Changed(first,second,worker), stationary = Changed(first,second,roof);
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
    }
}
