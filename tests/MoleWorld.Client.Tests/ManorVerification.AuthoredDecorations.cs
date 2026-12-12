using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client;
using MoleWorld.Simulation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private const int AuthoredTarot = 16074, AuthoredPaving = 50001;
    private const int TarotShelf = 14, PavingShelf = 11, AuthoredOpeningCoins = 1000, AuthoredOpeningShells = 13;
    private const string AuthoredMarker = "单机原创｜";
    private static readonly int[] AuthoredTarotIds =
        [16074, 16075, 16081, 16084, 16085, 16086, 16087, 16088, 16089, 16090, 16095, 16096, 16097];
    private static readonly Tile AuthoredWarehouse = new(84, 12);
    internal string? AuthoredDecorationSession { get; init; }

    private IEnumerable<bool> VerifyAuthoredDecorations(string mode)
    {
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        if (mode == "authored-decoration")
        {
            Require(Storage!.UserData.Read("manor/home.bin") == null, "the authored shop check needs a fresh profile");
            var farm = FarmGame.CreateEstate(scene.Map, CurrentTime,
                [new(new(94, 9), 5001, 0, 4, 0), new(AuthoredWarehouse, FarmGame.GoodsWarehouseId, 0, 4, 0)]);
            typeof(FarmGame).GetProperty(nameof(FarmGame.ActiveQuestId))!.SetValue(farm, 99);
            farm.UpdateAchievements(0);
            foreach (var milestone in ManorAchievements.All) farm.ReadAchievement(milestone.Id);
            SetFixtureBalance(farm, coins: AuthoredOpeningCoins, experience: 0, shells: AuthoredOpeningShells);
            Storage.UserData.Write("manor/home.bin", farm.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        }
        else testTime = testTime.AddDays(mode == "authored-decoration-reload" ? 1 : 2);

        EnterWithPrimaryTouch();
        yield return true;
        Require(InManor && Game.Level == 1 && Game.GetStructureId(AuthoredWarehouse) == FarmGame.GoodsWarehouseId,
            $"enter the level-one manor with its completed goods warehouse (map {InManor}, level {Game.Level}, " +
            $"warehouse {Game.GetStructureId(AuthoredWarehouse)}, XP {Game.Experience}, quest {InMainQuestDialog})");

        int Price(int id) => id switch { AuthoredPaving => 240, 16096 or 16097 => 180, _ => 120 };
        int closingCoins = AuthoredOpeningCoins - Price(AuthoredTarot) - Price(AuthoredPaving);
        var pavingItem = ManorCatalog.Default.FindItem(AuthoredPaving)!;
        void CheckWallet(int coins) => Require(Game.Coins == coins && Game.BonusCurrency == AuthoredOpeningShells &&
            Game.Experience == 0 && Game.ResidenceWorkers.Count == 0, "only the quoted bean payment changed");
        Rect PictureBounds(int id, Tile site, ArtRegion sprite)
        {
            var item = ManorCatalog.Default.FindItem(id)!;
            Vector2 foot = ToScreen(site) + scene.BedFoot(site) - scene.Center(site);
            float anchor = (float)item.SizeX / (item.SizeX + item.SizeY);
            return new((int)MathF.Round(foot.X - sprite.Source.Width * (Game.IsFlipped(site) ? 1 - anchor : anchor)),
                (int)MathF.Round(foot.Y - sprite.Source.Height), sprite.Source.Width, sprite.Source.Height);
        }
        void CheckPlaced(int id, Tile site, bool flipped, int[] pixels)
        {
            Require(Game.GetStructureId(site) == id && Game.GetLand(site) == LandStage.Ready &&
                Game.IsFlipped(site) == flipped && Game.GetProduction(site, CurrentTime) == null && Game.StoredCount(id) == 0,
                $"{id} is placed once, facing as selected, with no construction or periodic reward");
            ArtRegion world = art.Catalog.World(id)!.Value;
            Rect bounds = PictureBounds(id, site, world);
            MatchScreenArt(pixels, world.Id, bounds.X, bounds.Y, 8, world.Source, flipped);
        }

        string receipt = Path.Combine(runRoot, "authored-decoration-sites.bin");
        if (mode == "authored-decoration")
        {
            using var expectedLabel = Render.GraphicsDriver.CreateRenderTarget(200, 28);
            var graphics = Render.CreateGraphics(expectedLabel);
            graphics.Clear(new Color(0, 0, 0, 0));
            using var labelHud = new ManorHud(Fonts, art);
            labelHud.Wrap(graphics, AuthoredMarker, new(0, 0, 200, 28), 20, Color.White);
            var label = new int[200 * 28];
            Render.GraphicsDriver.GetImageData(expectedLabel, label);
            var tarotShelf = ManorStore.Merchandise(Game, TarotShelf);
            var pavingShelf = ManorStore.Merchandise(Game, PavingShelf);
            var tarot = tarotShelf.Where(item => AuthoredTarotIds.Contains(item.Id)).ToArray();
            var paving = pavingShelf.Where(item => item.Id == AuthoredPaving).ToArray();
            Require(tarot.Select(item => item.Id).Order().SequenceEqual(AuthoredTarotIds) && paving.Length == 1 &&
                tarotShelf.All(item => item.Id != AuthoredPaving) && pavingShelf.All(item => !AuthoredTarotIds.Contains(item.Id)),
                "多彩生活 holds thirteen tarot pieces and 路面地形 holds one star mosaic, each listed once");
            var uniqueArt = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in tarot.Concat(paving))
            {
                int id = item.Id;
                int group = id == AuthoredPaving ? PavingShelf : TarotShelf;
                string asset = $"Manor_shop_offline_{id}";
                Require(ManorStore.RetailGroup(id) == group && item.OfflineLevel == 1 && item.CostGold == Price(id) &&
                    item.CostVipGold == 0 && item.BuildSeconds == 0 && item.Description.StartsWith(AuthoredMarker, StringComparison.Ordinal) &&
                    art.Catalog.Icon(id) is {} icon && icon.Id == asset && art.Catalog.World(id) == icon,
                    $"{id} has its authored art and affordable offline-decor price on shelf {group}");

                Tap(new(946, 711));
                SelectStoreItem(id);
                yield return true;
                var screen = id is AuthoredTarot or AuthoredPaving ? Capture($"authored-shop-{id}") : ReadFrame();
                var region = art.Catalog.Icon(id)!.Value;
                var texture = art.Picture(region.Id);
                Require(region.Source == new Rect(0, 0, texture.Width, texture.Height), $"{id} has its own full-size texture");
                Require(id == AuthoredPaving ? texture.Width == 120 && texture.Height == 57 :
                    texture.Width is >= 46 and <= 93 && texture.Height is >= 65 and <= 112,
                    $"{id} fits its in-game art dimensions ({texture.Width} × {texture.Height})");
                var texels = new int[texture.Width * texture.Height];
                Render.GraphicsDriver.GetImageData(texture, texels);
                var digest = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(texels.AsSpan())));
                Require(uniqueArt.Add(digest), $"{id} artwork is pixel-distinct from every earlier shelf preview");
                MatchScreenArt(screen, asset, 54 + (207 - texture.Width) / 2, 350 + (207 - texture.Height) / 2, 8, region.Source);
                int visible = 0, painted = 0;
                for (int y = 0; y < 28; y++)
                for (int x = 0; x < 200; x++)
                {
                    if ((uint)label[y * 200 + x] >> 24 < 245) continue;
                    visible++;
                    if (IsImageColor(screen[(353 + y) * Width + 285 + x], 0xffffff, 18)) painted++;
                }
                Require(visible > 65 && painted >= visible * .9, $"{id} paints the offline-authored label ({painted}/{visible} samples)");
                Console.WriteLine($"D3D11 authored shelf {group}, artwork {id} {texture.Width} × {texture.Height}, label {painted}/{visible} pixels.");
                Key(KeyCode.Escape);
                Require(InManor, $"exit the selected decoration {id} to the map");
            }
            CheckWallet(AuthoredOpeningCoins);

            Tile placedTarot = default, placedPaving = default;
            int paid = 0;
            foreach (int id in new[] { AuthoredTarot, AuthoredPaving })
            {
                Tap(new(946, 711));
                SelectStoreItem(id);
                Tap(new(266, 683));
                Require(InManor && EditingObject && Game.SelectedConstructionId == id && Game.OwnedCount(id) == 0,
                    $"purchasing {id} opens an unpaid map preview");
                CheckWallet(AuthoredOpeningCoins - paid);
                bool flipped = id == AuthoredTarot;
                var target = flipped ? new Vector2(405, 470) : new Vector2(645, 440);
                Tile site = PickVisibleTile(tile => Game.CanPreviewPlacement(null, tile, id, flipped, false) &&
                    (id != AuthoredPaving || Game.Map.Footprint(tile, pavingItem).All(cell => !Game.IsWalkBlocked(cell))), target);
                if (flipped) TapEditTool(1);
                PlaceOnMap(site);
                Require(InManor && !EditingObject && Game.OwnedCount(id) == 1, $"confirm buys exactly one copy of {id}");
                paid += Price(id);
                CheckWallet(AuthoredOpeningCoins - paid);
                yield return true;
                CheckPlaced(id, site, flipped, Capture($"authored-map-{id}"));
                if (flipped) placedTarot = site;
                else placedPaving = site;
            }
            Tile[] footprint = Game.Map.Footprint(placedPaving, pavingItem);
            Require(footprint.Length == 4 && footprint.All(cell => !Game.IsWalkBlocked(cell)),
                "the painted 2×2 star mosaic leaves all four cells walkable");
            Require(footprint.Any(cell => cell != placedPaving && Game.CanPreviewPlacement(null, cell, AuthoredTarot, false, false)),
                "an ordinary decoration can share a non-anchor cell of the paving footprint");
            var cameraBeforeTap = ManorCameraReference();
            long revisionBeforeTap = Game.Revision;
            Tap(ToScreen(placedPaving));
            Require(InManor && ManorCameraReference() == cameraBeforeTap && Game.Revision == revisionBeforeTap,
                "tapping the star mosaic behaves like tapping ordinary ground");

            Key((KeyCode)'E');
            Tap(new(80, 720));
            Require(HighlightingRoads, "the editor enters its normal road-highlight mode");
            yield return true;
            Capture("authored-paving-road-outline");
            Tap(new(80, 720));
            foreach (var (id, site) in new[] { (AuthoredTarot, placedTarot), (AuthoredPaving, placedPaving) })
            {
                Tap(ToScreen(site));
                Require(EditingObject && PreviewTile == site && Game.CanStoreStructure(site), $"edit selects {id} for goods storage");
                TapEditTool(3);
                if (id == AuthoredTarot) { yield return true; Capture("authored-store-confirm"); }
                Tap(new(433, 468));
                Require(Game.GetStructureId(site) == 0 && Game.StoredCount(id) == 1, $"confirm moves {id} to storage once");
            }
            Tap(new(950, 722));
            CheckWallet(closingCoins);
            using var save = new BinaryWriter(File.Create(receipt));
            save.Write(placedTarot.X);
            save.Write(placedTarot.Y);
            save.Write(placedPaving.X);
            save.Write(placedPaving.Y);
            Console.WriteLine("D3D11 authored decorations: two shelves, 14 distinct game-size previews and offline labels, exact 120/240-bean purchases, walkable paving and two stored items.");
            yield break;
        }

        using var coordinates = new BinaryReader(File.OpenRead(receipt));
        var tarotSite = new Tile(coordinates.ReadInt32(), coordinates.ReadInt32());
        var pavingSite = new Tile(coordinates.ReadInt32(), coordinates.ReadInt32());
        CheckWallet(closingCoins);
        if (mode == "authored-decoration-returned")
        {
            var screen = Capture("authored-map-cold-return");
            CheckPlaced(AuthoredTarot, tarotSite, true, screen);
            CheckPlaced(AuthoredPaving, pavingSite, false, screen);
            Require(Game.Map.Footprint(pavingSite, pavingItem).All(cell => !Game.IsWalkBlocked(cell)), "returned paving is still walkable after restart");
            Require(Game.WarehouseContents(FarmGame.GoodsWarehouseId).Length == 0, "returned pieces are not duplicated in cold warehouse stock");
            Console.WriteLine("D3D11 second authored-decor restart restored both map sprites, original facing and the wallet without a reward or duplicate stock.");
            yield break;
        }

        Require(Game.GetStructureId(tarotSite) == 0 && Game.GetStructureId(pavingSite) == 0 &&
            Game.WarehouseContents(FarmGame.GoodsWarehouseId).SequenceEqual(
                [new StoredStack(AuthoredTarot, 0, 1, true), new StoredStack(AuthoredPaving, 0, 1, false)]),
            "cold reload preserves each stored decoration and removes both map copies");
        foreach (var (id, site) in new[] { (AuthoredTarot, tarotSite), (AuthoredPaving, pavingSite) })
        {
            OpenPhysicalWarehouse(AuthoredWarehouse);
            if (id == AuthoredTarot) { yield return true; Capture("authored-warehouse-cold"); }
            Tap(new(803, 196));
            Require(EditingObject && Game.StoredCount(id) == 1, $"the first goods warehouse row previews {id} without consuming stock");
            PlaceOnMap(site);
            CheckWallet(closingCoins);
            yield return true;
            CheckPlaced(id, site, id == AuthoredTarot, Capture($"authored-map-returned-{id}"));
        }
        Console.WriteLine("D3D11 authored-decor cold reload restored stock and redeployed both paid pieces without spending again.");
    }
}
