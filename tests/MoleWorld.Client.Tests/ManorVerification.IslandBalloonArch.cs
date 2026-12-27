using WindEngine.Input;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    private const int BalloonArchSeconds = 300;

    private IEnumerable<bool> VerifyIslandBalloonArch(string session, Action travel)
    {
        const int archId = 22012, warehouseId = 32021;
        const int beans = 10_000, shells = 10, popularity = 500, price = 3000;
        const int baseXp = 1500, basePopularity = 2400, rewardXp = 1769, rewardPopularity = 2831;
        var tile = new IslandTile(93, 16);
        var warehouse = new IslandTile(74, 21);
        int xp = IslandStoryLevelXp(30);
        using var content = new ManorContent(Resources);
        var map = JsonSerializer.Deserialize(content.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
        var archType = map.Economy.Decor.Single(item => item.Id == archId);
        Require(archType is { Level: 30, Width: 1, Height: 4, Coins: price, Shells: 0, BuildSeconds: BalloonArchSeconds,
            NeedsWorker: true, Xp: baseXp, Popularity: basePopularity }, "22012 matches the original construction row.");
        long Now() => CurrentTime.ToUnixTimeSeconds();
        int StaffAvailable() => ReadIslandModel(map, Now).AvailableStaff;
        static PlacedDecor? Arch(IslandSave state) => state.Decor.SingleOrDefault(item => item.Id == archId);
        void CheckWallet(IslandSave state, bool placed, bool finished)
        {
            Require(state.Coins == beans - (placed ? price : 0) && state.Potatoes == shells &&
                state.Experience == xp + (finished ? rewardXp : 0) &&
                state.Popularity == popularity + (finished ? rewardPopularity : 0),
                $"Unexpected arch balance: {state.Coins} beans, {state.Potatoes} shells, {state.Experience} XP, {state.Popularity} popularity.");
        }

        Directory.CreateDirectory(images);
        if (session == "island-balloon-arch")
        {
            var seed = new GoldenIslandGame(map, null, xp, Now).State;
            seed.Coins = beans;
            seed.Potatoes = shells;
            seed.Popularity = popularity;
            seed.Staff = 1;
            seed.HasCollected = true;
            seed.Story = new() { LastQuestChapter = 2, ReadLevelChapter = true };
            seed.Decor.Add(new(warehouseId, warehouse));
            InstallIslandFixture(seed, xp);
        }
        else
        {
            var saved = ReadAccountIsland();
            bool finished = session == "island-balloon-arch-finished";
            Require(Arch(saved) is {} arch && arch.Site == tile &&
                arch.ConstructionReady == (finished ? 0 : Now() + 1),
                "The cold save has the expected arch footprint and deadline.");
            CheckWallet(saved, placed: true, finished: finished);
        }

        travel();
        yield return true;
        var view = ActiveIslandView ?? throw new InvalidDataException("The seaplane did not arrive on Golden Island.");
        Require(!InIslandStory, "The Golden Island fixture opens the map.");
        if (session == "island-balloon-arch")
        {
            var catalog = JsonSerializer.Deserialize(content.Data("IslandStoreCatalog"), IslandStoreJson.Default.IslandStoreCatalog)!;
            int shelfCount = catalog.Offers.Count(offer => offer.Group == 15);
            void SelectArch()
            {
                Tap(new(945, 718));
                Tap(new(304, 376));
                Tap(new(512, 621));
                for (int i = 0; i < shelfCount && view.SelectedStoreId != archId; i++) Key(KeyCode.Right);
                Require(view.InIslandStore && view.SelectedStoreId == archId, "The original decoration shelf offers 22012.");
            }

            var arriving = ReadAccountIsland();
            CheckWallet(arriving, placed: false, finished: false);
            Require(Arch(arriving) == null && StaffAvailable() == 1, "Begin with one available island worker and no arch.");
            SelectArch();
            yield return true;
            var art = content.Picture("GoldenIslandDecor22012");
            MatchScreenArt(Capture("balloon-arch-shelf"), "GoldenIslandDecor22012",
                54 + (207 - art.Width) / 2, 350 + (207 - art.Height) / 2, 8);
            Tap(new(266, 683));
            Require(!view.InIslandStore && Arch(ReadAccountIsland()) == null, "Buying from the shelf opens placement.");
            CheckWallet(ReadAccountIsland(), placed: false, finished: false);
            var point = view.IslandTileScreen(tile);
            Require(InMapView(point), "The construction footprint is visible on the map.");
            ConfirmIslandDraft(view, tile);
            var building = ReadAccountIsland();
            Require(Arch(building) is {} arch && arch.Site == tile && arch.ConstructionReady == Now() + BalloonArchSeconds &&
                StaffAvailable() == 0, "Placing the arch reserves one worker and saves a 300-second construction deadline.");
            CheckWallet(building, placed: true, finished: false);
            yield return true;
            Capture("balloon-arch-construction");

            SelectArch();
            Tap(new(266, 683));
            Require(view.InIslandStore && Arch(ReadAccountIsland()) == Arch(building) && StaffAvailable() == 0,
                "The staffed construction blocks a second purchase.");
            CheckWallet(ReadAccountIsland(), placed: true, finished: false);
            yield return true;
            Capture("balloon-arch-worker-busy");
            Console.WriteLine("Golden Island: placed balloon arch 22012 at the original price and saved its five-minute job and occupied worker.");
            yield break;
        }

        foreach (bool frame in ResizeIslandWide()) yield return frame;
        var viewport = view.Viewport;
        int right = viewport.X + viewport.Width;
        int sidePanelOffset = right - Width;
        Require(viewport.X < 0 && PresentedFrameImage.Width == viewport.Width, "The cold island map opens in the wide viewport.");
        if (session == "island-balloon-arch-reload")
        {
            var restored = ReadAccountIsland();
            Require(Arch(restored)?.ConstructionReady == Now() + 1 && StaffAvailable() == 0,
                "A cold flight restores the construction and worker one second before the deadline.");
            CheckWallet(restored, placed: true, finished: false);
            Tap(view.IslandObjectScreen(archId, tile));
            Require(view.InDecorConstruction, "The restored map scaffold opens the construction panel.");
            yield return true;
            Require(PresentedFrameImage.Width == viewport.Width, "The worksite details preserve the island viewport.");
            Capture("balloon-arch-construction-reload", presented: true);
            Tap(new(right - 46, 45));
            Require(!view.InDecorConstruction, "The worksite close button follows the right edge.");
            Tap(view.IslandObjectScreen(archId, tile));
            Tap(new(viewport.X + 16, 400));
            Require(!view.InDecorConstruction, "The visible area to the left of the island worksite panel dismisses it.");
            Tap(view.IslandObjectScreen(archId, tile));
            Require(view.InDecorConstruction, "The worksite remains selectable before its deadline.");
            shopTestTime = shopTestTime.AddSeconds(1);
            base.OnUpdate(TimeSpan.FromSeconds(2));
            var completed = ReadAccountIsland();
            Require(!view.InDecorConstruction && Arch(completed) is {} done && done.Site == tile &&
                done.ConstructionReady == 0 && StaffAvailable() == 1,
                "The deadline clears the construction panel and releases its worker.");
            CheckWallet(completed, placed: true, finished: true);
            yield return true;
            Capture("balloon-arch-finished", presented: true);
            Console.WriteLine($"Golden Island: cold save restored construction. Expiry released its worker and paid base {baseXp} XP and {basePopularity} popularity with VIP6 yield ({rewardXp} XP, {rewardPopularity} popularity).");
            yield break;
        }

        var reopened = ReadAccountIsland();
        Require(Arch(reopened) is {} placedArch && placedArch.Site == tile && placedArch.ConstructionReady == 0 &&
            StaffAvailable() == 1, "The completed arch reopens at its saved footprint with an available worker.");
        CheckWallet(reopened, placed: true, finished: true);

        void EditTool(int index)
        {
            var box = view.IslandEditTool(index);
            Tap(new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2));
        }

        Tap(new(right - 78, 718));
        Require(view.InIslandStore, "Open the island shop on the wide map.");
        Tap(new(right - 323, 131));
        Require(view.InIslandEdit, "Open the original island edit tools.");
        Tap(view.IslandObjectScreen(archId, tile));
        Require(view.IslandEditSite == tile, "Select the finished arch.");
        EditTool(3);
        Tap(new(444, 466));
        var stored = ReadAccountIsland();
        Require(Arch(stored) == null && stored.IslandGoods.GetValueOrDefault(archId) == 1, "Store the completed arch.");
        CheckWallet(stored, placed: true, finished: true);
        Tap(new(right - 78, 718));
        Tap(new(right - 60, 100));
        Require(!view.InIslandStore && !view.InIslandEdit, "Return to the wide map from the store toolbar.");
        for (int i = 0; i < 5; i++) Key(KeyCode.Left);
        Tap(view.IslandObjectScreen(warehouseId, warehouse));
        Require(view.InIslandWarehouse, "Open the warehouse from the island map.");
        Tap(new(854 + sidePanelOffset, 579));
        Tap(new(839 + sidePanelOffset, 187));
        Require(view.InIslandEdit && view.IslandEditSite.HasValue, "Take the arch out of inventory.");
        PositionIslandDraft(view, tile);
        Require(view.IslandEditSite == tile, "Move the stored arch back to its footprint.");
        EditTool(0);
        var returned = ReadAccountIsland();
        Require(Arch(returned) is {} returnedArch && returnedArch.Site == tile && returnedArch.ConstructionReady == 0 &&
            !returned.IslandGoods.ContainsKey(archId) && StaffAvailable() == 1,
            "Replacing a finished arch uses the stored item and leaves the worker available.");
        CheckWallet(returned, placed: true, finished: true);
        yield return true;
        Capture("balloon-arch-warehouse-return", presented: true);
        Console.WriteLine("Golden Island: completed arch survives a second cold load and can be stored and placed again without a second construction or award.");
    }
}
