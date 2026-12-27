using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? EditingSession { get; init; }

    private IEnumerable<bool> VerifyEditingSession(bool reload)
    {
        if (!reload) SupplyWarehouseFunds();
        EnterWithPrimaryTouch();
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        if (!reload)
        {
            Require(Game.BeginFishing() && Game.CompleteFishing(1,400000) && Game.BeginCutFruit() &&
                Game.CompleteCutFruit(1,0,5000),"fund isolated edit fixture");
            yield return true;
            foreach (bool frame in VerifyEditing()) yield return frame;
        }
        else
        {
            using var saved = new BinaryReader(File.OpenRead(Path.Combine(runRoot,"edit-receipt.bin")));
            Tile tile = new(saved.ReadInt32(),saved.ReadInt32());
            bool flipped = EditingSession != "editing-native-readback";
            Require(Game.GetStructureId(tile)==7001 && Game.IsFlipped(tile)==flipped && Game.StoredCount(7001)==0,
                "new Windows process restored furniture position, facing and quantity");
            if (!flipped)
            {
                Capture("native-aot-facing-readback");
                Console.WriteLine($"Read back NativeAOT-generated save. Object 7001 at {tile}, facing original, stock zero.");
                yield break;
            }
            Capture("edit-new-process-reload");
            Key((KeyCode)'B'); Tap(new(701,131));
            Vector2 at = ToScreen(tile);
            Tap(at);
            Require(EditingObject,"restored object can be selected again");
            Rect flip = EditToolRect(1), confirm = EditToolRect(0);
            File.WriteAllLines(Path.Combine(runRoot,"edit-points.txt"),[
                $"{(int)at.X},{(int)at.Y}", $"{flip.X+31},{flip.Y+31}", $"{confirm.X+31},{confirm.Y+31}"]);
            yield return true; Capture("edit-reload-tools");
            Console.WriteLine($"Second D3D11 process restored 7001 at {tile}, flipped, stock zero.");
        }
    }

    private void SupplyWarehouseFunds()
    {
        using var content = new ManorContent(Resources);
        var scene = ManorScene.Load(content.Data("Manor_home"));
        var farm = FarmGame.CreateEstate(scene.Map, CurrentTime, scene.InitialObjects);
        SetFixtureBalance(farm, shells: 500);
        Storage!.UserData.Write("manor/home.bin", farm.Save());
    }

    private IEnumerable<bool> VerifyEditing()
    {
        Tile ChooseFront(Func<FarmGame, Tile, bool> tryPlace)
        {
            byte[] save = Game.Save();
            var candidates = from x in Enumerable.Range(0, Game.Map.Width) from y in Enumerable.Range(0, Game.Map.Height)
                             let cell = new Tile(x, y)
                             where InMapView(ToScreen(cell)) && !Game.IsWalkBlocked(cell) &&
                                 Game.GetStructureId(cell) == 0
                             orderby Vector2.DistanceSquared(ToScreen(cell), new(512, 450))
                             select cell;
            foreach (Tile candidate in candidates)
                if (FarmGame.TryLoad(Game.Map, save, CurrentTime, out var copy) && tryPlace(copy, candidate)) return candidate;
            throw new InvalidOperationException("No visible placement site for editing.");
        }
        Tile Buy(int id)
        {
            Require(Game.SelectConstruction(id), "select warehouse fixture item");
            var cell = ChooseFront((g, t) => g.PlaceConstruction(t, CurrentTime));
            Require(Game.PlaceConstruction(cell, CurrentTime), "place warehouse fixture item");
            Game.Update(120, CurrentTime);
            return cell;
        }
        var warehouse = Buy(14152);
        var original = Buy(7001);
        base.OnUpdate(TimeSpan.FromSeconds(3.1));
        Key((KeyCode)'B');
        Tap(new(701,131));
        yield return true;
        Capture("edit-map-signs");
        Tap(new(80,720));
        Require(HighlightingRoads,"native lower-left sign highlights roads");
        Tap(new(80,720));
        Tap(ToScreen(original));
        Require(EditingObject && Game.CanStoreStructure(original),"physical warehouse unlocks the storage control");
        TapEditTool(1);
        Require(!Game.IsFlipped(original) && PlayingFarmSound(39),"flip is a preview with the original sound until confirmed");
        DragBuilding(original,warehouse);
        yield return true;
        var blocked = Capture("edit-blocked-placement");
        TapEditTool(0);
        Require(EditingObject && Game.GetStructureId(original)==7001 && Game.GetStructureId(warehouse)==14152,
            "blocked drop preserves both existing objects");
        using var art = new ManorContent(Resources);
        var log = art.Catalog.Structure(7001, 0)!.Value;
        int tileHeight = ManorScene.Load(art.Data("Manor_home")).TileHeight;
        Vector2 Foot(Tile t) => ToScreen(t) + new Vector2(0, tileHeight * .5f);
        // The blocked frame supplies the background for the cyan preview. Its toolbar must not cover the sample.
        var tools = EditToolRect(0);
        tools.Width = EditToolRect(4).X + tools.Width - tools.X;
        bool ClearOfTools(Tile site)
        {
            var foot = Foot(site);
            var sprite = new Rect((int)MathF.Round(foot.X - log.Source.Width / 3f), (int)foot.Y - log.Source.Height,
                log.Source.Width, log.Source.Height);
            var overlap = tools.Intersection(sprite);
            return overlap.Width <= 0 || overlap.Height <= 0;
        }
        var destination = ChooseFront((g,t) => ClearOfTools(t) && g.EditStructure(original,t,true,CurrentTime) && g.FlipStructure(t,CurrentTime));
        DragBuilding(warehouse,destination);
        Require(Game.GetStructureId(original)==7001 && Game.GetStructureId(destination)==0,
            "dragging a placed object leaves saved layout untouched");
        yield return true;
        var valid = Capture("building-edit");
        MatchPlacementPreview(art, log, Foot(warehouse), valid, blocked, false, 2f/3, mirrored: true);
        MatchPlacementPreview(art, log, Foot(destination), blocked, valid, true, 2f/3, mirrored: true);
        TapEditTool(0);
        Require(Game.IsFlipped(destination) && Game.GetStructureId(original)==0,"green check commits the move and facing");
        Tap(ToScreen(destination)); TapEditTool(3);
        yield return true; Capture("edit-store-confirmation");
        Tap(new(590,468));
        Require(EditingObject && Game.StoredCount(7001)==0,"cancel storage preserves placed object");
        TapEditTool(3); Tap(new(433,468));
        Require(!EditingObject && Game.StoredCount(7001)==1 && Game.GetStructureId(destination)==0,"confirm stores furniture");
        Tap(new(950,722));
        Require(!InManor, "the edit return sign returns to the shop that opened it");
        Key(KeyCode.Escape);
        Require(InManor, "closing the shop returns to the manor before inspecting the warehouse");
        OpenPhysicalWarehouse(warehouse);
        Require(InPhysicalStock,"completed warehouse opens the original right-hand goods list");
        yield return true; Capture("warehouse");
        var stock = Game.GetStoredStacks().Where(row=>ManorCatalog.Default.FindItem(row.Id)?.Type != 5).ToArray();
        int rowIndex=Array.FindIndex(stock,row=>row.Id==7001);
        Require(rowIndex is >=0 and <3,"fixture log is a visible warehouse row");
        Tap(new(800,185+rowIndex*179));
        int coins=Game.Coins, xp=Game.Experience;
        TapEditTool(2);
        Require(InPhysicalStock && !EditingObject && Game.StoredCount(7001) == 1 && Game.Coins == coins,
            "canceling a goods preview returns to the goods list without consuming the log");
        Tap(new(800,185+rowIndex*179));
        PlaceOnMap(destination);
        Require(Game.GetStructureId(destination)==7001 && Game.StoredCount(7001)==0 && Game.IsFlipped(destination) &&
            Game.Coins==coins && Game.Experience==xp,"redeployment preserves facing and the wallet");
        Key((KeyCode)'E'); Tap(ToScreen(destination)); TapEditTool(3); Tap(new(433,468)); Tap(new(940,718));
        Key((KeyCode)'B');
        Tap(new(96,376)); Tap(new(237,356)); Tap(new(400,147));
        yield return true; Capture("shop-warehouse");
        Tap(new(266,683)); PlaceOnMap(destination);
        Require(Game.GetStructureId(destination)==7001 && Game.StoredCount(7001)==0 && Game.IsFlipped(destination) &&
            Game.Coins==coins && Game.Experience==xp,"shop and physical stock settle the same object");
        yield return true; Capture("edit-restored-on-map");
        var saved=Storage!.UserData.Read("manor/home.bin");
        Require(saved != null && FarmGame.TryLoad(Game.Map,saved,CurrentTime,out var restored) &&
            restored.GetStructureId(destination)==7001 && restored.IsFlipped(destination) && restored.StoredCount(7001)==0,
            "stored game on disk preserves final placement and facing");
        using var receipt = new BinaryWriter(File.Create(Path.Combine(runRoot,"edit-receipt.bin")));
        receipt.Write(destination.X); receipt.Write(destination.Y);
        Console.WriteLine("D3D11 native shop edit sign, road toggle, drag preview, facing, confirm, storage cancellation, physical warehouse, shop, redeployment and disk reload passed.");
    }

    private void TapEditTool(int index)
    {
        Rect box=EditToolRect(index);
        Require(EditingObject && box.Width==62,"original object toolbar is attached");
        Tap(new(box.X+31,box.Y+31));
    }

    private void PlaceOnMap(Tile destination, bool keepPlacing = false)
    {
        if (PreviewTile is {} start && start != destination) DragBuilding(start,destination);
        else if (PreviewTile == null) Tap(ToScreen(destination));
        Require(!EditingObject || PreviewTile == destination,$"preview should reach {destination} but reached {PreviewTile}");
        if (EditingObject) TapEditTool(0);
        // These scenarios buy or retrieve just one item. Dismiss a successful follow-up preview.
        if (!keepPlacing && EditingObject && PlacementError == null && Game.GetStructureId(destination) != 0) TapEditTool(2);
    }

    private void DragBuilding(Tile from,Tile to)
    {
        InputPoint Pixel(Vector2 p) => new(Viewport.Transform.LogicalToPixels(p.X, p.Y));
        var a=ToScreen(from);
        var b=ToScreen(to);
        Input.Dispatch(InputEvent.Mouse(new(Pixel(a),InputButtonState.Pressed,InputButtonState.Released,0)));
        Input.Dispatch(InputEvent.Mouse(new(Pixel((a+b)*.5f),InputButtonState.Pressed,InputButtonState.Released,0)));
        Input.Dispatch(InputEvent.Mouse(new(Pixel(b),InputButtonState.Pressed,InputButtonState.Released,0)));
        Input.Dispatch(InputEvent.Mouse(new(Pixel(b),InputButtonState.Released,InputButtonState.Released,0)));
    }
}
