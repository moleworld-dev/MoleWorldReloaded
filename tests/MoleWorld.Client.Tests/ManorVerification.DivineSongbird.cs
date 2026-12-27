using MoleWorld.Client;
using WindEngine.Input;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool DivineSongbirdSession { get; init; }
    internal bool SaveDivineBird { get; init; }
    internal bool ResumeDivineBird { get; init; }

    private void ResolveOptionalDivineGift()
    {
        if (!Game.PlacingDivinePrize) return;
        Require(EditingObject, "Divination must offer a physical prize directly on the map.");
        Key(KeyCode.Escape);
        Tap(new(442, 464));
        Require(!EditingObject && Game.PendingDivineItem == 0, "The single prize has been declined.");
    }

    private IEnumerable<bool> VerifyDivineSongbird()
    {
        const int songbird = 14804, warehouseId = FarmGame.GoodsWarehouseId;
        testTime = new DateTimeOffset(2026, 1, 1, 4, 0, 0, TimeSpan.Zero);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(fixture, shells: 40, experience: 13000);
        Tile FindSite(FarmGame estate, int id, Tile near, bool fromStock) =>
            (from x in Enumerable.Range(91, 17) from y in Enumerable.Range(11, 11)
             let tile = new Tile(x, y)
             where estate.CanPreviewPlacement(null, tile, id, false, fromStock)
             orderby Vector2.DistanceSquared(scene.Center(tile), scene.Center(near))
             select tile).First();
        Tile warehouse = FindSite(fixture, warehouseId, new(96, 14), false);
        Require(fixture.SelectConstruction(warehouseId) && fixture.PlaceConstruction(warehouse, CurrentTime) &&
            fixture.BeginDivine(CurrentTime, new DivineWindowRoll(60)) && fixture.ContinueDivine(new DivineWindowRoll(15)) &&
            fixture.DivineRound == 2 && fixture.DivineRewardId == songbird && fixture.StoredCount(songbird) == 0,
            "the isolated save opens with the real second-round bird prize still unclaimed");
        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        if (!ResumeDivineBird)
        {
            Storage!.UserData.Write("manor/home.bin", fixture.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        }
        Tap(new(512, 686)); yield return true;
        Require(InManor, "enter the prepared manor");
        frameClockPaused = true;
        base.OnActiveChanged(true);

        if (!ResumeDivineBird)
        {
            OpenGamesFromService(); Tap(new(576, 214)); Tap(new(650, 410)); yield return true;
            Require(!InManor && Game.DivineRound == 2 && Game.DivineRewardId == songbird && Game.StoredCount(songbird) == 0,
                "the saved bird appears on the normal second-round reward screen");
            Tap(new(359, 680)); yield return true;
        }
        Require(InManor && Game.DivineRound == 0 && Game.PendingDivineItem == songbird && Game.StoredCount(songbird) == 0,
            "Keep All advances directly to the exact bird, with no warehouse copy");
        Capture(ResumeDivineBird ? "01-divine-songbird-restored" : "01-divine-songbird-claimed");
        if (SaveDivineBird) yield break;
        Tile site = FindSite(Game, songbird, new(103, 16), false);
        Require(EditingObject && Game.CanPreviewPlacement(null, site, songbird, true, false), "the bird remains a two-facing map gift");
        var balance = (Game.Coins, Game.BonusCurrency, Game.Experience);
        PlaceOnMap(site); yield return true;
        Require(InManor && Game.GetStructureId(site) == songbird && Game.StoredCount(songbird) == 0 &&
            (balance.Coins + 300, balance.BonusCurrency, balance.Experience) == (Game.Coins, Game.BonusCurrency, Game.Experience),
            "placing the bird releases the 300 coins from round one");

        var notes = new[] { art.Picture("Scenery_songbird_note1"), art.Picture("Scenery_songbird_note2") };
        Require(notes[0] is { Width: 9, Height: 11 } && notes[1] is { Width: 13, Height: 13 }, "the two distinct note images retain their source sizes");
        var samples = notes.Select(note =>
        {
            var pixels = new int[note.Width * note.Height];
            Render.GraphicsDriver.GetImageData(note, pixels);
            return pixels;
        }).ToArray();
        void CheckNote(int[] frame, int index, Vector2 center, bool visible)
        {
            var note = notes[index];
            int left = (int)MathF.Round(center.X - note.Width / 2f), top = (int)MathF.Round(center.Y - note.Height / 2f);
            int solid = 0, matches = 0;
            for (int y = 0; y < note.Height; y++)
            for (int x = 0; x < note.Width; x++)
            {
                int source = samples[index][y * note.Width + x];
                if ((uint)source >> 24 != 255) continue;
                solid++;
                if (IsImageColor(frame[(top + y) * Width + left + x], source, 8)) matches++;
            }
            Require(solid > 4 && (visible ? matches >= solid * .7 : matches <= solid * .25),
                $"note {index + 1} at {center}: {matches}/{solid} matching source pixels, expected visible={visible}");
        }

        Vector2 foot = ToScreen(site) + scene.BedFoot(site) - scene.Center(site);
        foreach (bool mirrored in new[] { false, true })
        {
            if (mirrored)
            {
                Require(Game.FlipStructure(site, CurrentTime), "mirror the same bird on the map");
                yield return true;
            }
            Vector2 origin = new(MathF.Round(foot.X - 35) + (mirrored ? 29 : 41), MathF.Round(foot.Y - 70) + 78);
            Tap(origin + new Vector2(mirrored ? 21 : -21, -55));
            Require(InManor && (Audio == null || PlayingFarmSound("FarmObjectTouch_SOUND_059")), "tapping the original bird body starts SOUND_059");
            Vector2 first = origin + new Vector2(mirrored ? -15 : 5, -57);
            Vector2 second = origin + new Vector2(mirrored ? -18 : 18, -70);
            base.OnUpdate(TimeSpan.FromSeconds(.85)); yield return true;
            int[] singing = Capture(mirrored ? "04-songbird-mirrored" : "02-songbird-notes");
            CheckNote(singing, 0, first, true);
            CheckNote(singing, 1, second, true);
            base.OnUpdate(TimeSpan.FromSeconds(1.15)); yield return true;
            int[] resting = Capture(mirrored ? "05-mirrored-songbird-rest" : "03-songbird-rest");
            Vector2 drift = new(mirrored ? -1 : 1, -1);
            CheckNote(resting, 0, first + 5 * drift, false);
            CheckNote(resting, 1, second + 8 * drift, false);
            if (!mirrored)
            {
                base.OnUpdate(TimeSpan.FromSeconds(2.75)); yield return true;
                int[] nextCycle = ReadFrame();
                CheckNote(nextCycle, 0, first, true);
                CheckNote(nextCycle, 1, second, true);
            }
            Console.WriteLine($"Bird at {site}, mirrored={mirrored}: both iPad notes matched at 0.85s and disappeared at 2s. Audio device present={Audio != null}.");
        }
        Console.WriteLine("Placed the second-round prize directly, settled the first round, and verified its repeating 3.9s song.");
    }
}
