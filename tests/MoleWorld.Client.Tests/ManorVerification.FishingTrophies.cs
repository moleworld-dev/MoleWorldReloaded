using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool FishingTrophySession { get; init; }

    private IEnumerable<bool> VerifyFishingTrophies()
    {
        const int lakeId = 6008;
        const string saveKey = "manor/home.bin";
        int[][] targets = [[3, 0, 0, 0], [6, 3, 0, 0], [10, 6, 6, 0], [20, 10, 10, 6]];
        for (int degree = 1; degree <= targets.Length; degree++)
        {
            int[] catches = targets[degree - 1];
            Require(FarmGame.EarnedFishingTrophy(catches) == degree, $"the full catch threshold earns trophy {degree}");
            for (int species = 0; species < degree; species++)
            {
                int[] shortByOne = [.. catches];
                shortByOne[species]--;
                Require(FarmGame.EarnedFishingTrophy(shortByOne) == degree - 1,
                    $"trophy {degree} remains locked one fish short in species {species}");
            }
        }

        testTime = new DateTimeOffset(2026, 1, 1, 4, 0, 0, TimeSpan.Zero);
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var fixture = FarmGame.CreateEstate(scene.Map, CurrentTime, []);
        SetFixtureBalance(fixture, experience: 13000, shells: 60);
        Tile lake = (from x in Enumerable.Range(91, 16) from y in Enumerable.Range(9, 9)
                     let tile = new Tile(x, y)
                     where fixture.CanPreviewPlacement(null, tile, lakeId, false, false) &&
                           fixture.CanPreviewPlacement(null, tile, lakeId, true, false)
                     orderby Vector2.DistanceSquared(scene.Center(tile), scene.Center(new(99, 13)))
                     select tile).First();
        Require(fixture.SelectConstruction(lakeId) && fixture.PlaceConstruction(lake, CurrentTime) &&
            fixture.ArcadeRoomGame(lake) == 5 && fixture.CanPreviewPlacement(lake, lake, lakeId, true, false),
            "the built lake has room for both its 6x7 and mirrored 7x6 footprints");
        fixture.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) fixture.ReadAchievement(medal.Id);
        Storage!.UserData.Write(saveKey, fixture.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(fixture.Level));
        Tap(new(512, 686)); yield return true;
        if (InCampaign) { Key(KeyCode.Escape); yield return true; }
        Require(InManor && Game.GetStructureId(lake) == lakeId && !Game.IsFlipped(lake), "enter the estate with the original unflipped lake");
        frameClockPaused = true;

        var lakeArt = art.Catalog.World(lakeId)!.Value;
        Rect bodySource = lakeArt.Source;
        (int X, int Bottom) LakePosition(bool mirrored)
        {
            Vector2 foot = ToScreen(lake) + scene.BedFoot(lake) - scene.Center(lake);
            return ((int)MathF.Round(foot.X - bodySource.Width * (mirrored ? 7f / 13f : 6f / 13f)),
                (int)MathF.Round(foot.Y - bodySource.Height) + bodySource.Height);
        }
        Rect TrophyBounds(ArtRegion trophy, bool mirrored)
        {
            var body = LakePosition(mirrored);
            return new((int)MathF.Round(body.X + (mirrored ? 30 : 258) - trophy.Source.Width / 2f),
                (int)MathF.Round(body.Bottom - 133 - trophy.Source.Height / 2f), trophy.Source.Width, trophy.Source.Height);
        }
        void MatchTrophy(string screenshot, int degree, bool mirrored = false)
        {
            var trophy = art.Catalog.Variant(lakeId, degree)!.Value;
            Rect badge = TrophyBounds(trophy, mirrored);
            MatchScreenArt(Capture(screenshot), trophy.Id, badge.X, badge.Y, 6, trophy.Source, mirrored);
        }
        void Settle(int expectedDegree, int[] catches)
        {
            int before = Game.TotalFish;
            int hits = catches.Sum();
            Require(Game.ArcadeCooldownRemaining(lake, CurrentTime) == 0 && Game.BeginFishing() &&
                Game.CompleteArcadeRound(5, lake, false, hits, 12, 0, 0, true, CurrentTime, catches) &&
                Game.TotalFish == before + hits && Game.FishingTrophyDegree == expectedDegree,
                $"a paid round updates the real catch record and raises the lake to trophy degree {expectedDegree}");
            // Cross the six-hour payout cooldown and keep each map capture in the same daylight.
            testTime = testTime.AddDays(1);
            base.OnUpdate(TimeSpan.Zero);
        }

        Settle(0, [2, 0, 0, 0]); yield return true;
        var preview = art.Catalog.Variant(lakeId, 1)!.Value;
        Rect emptyBadge = TrophyBounds(preview, false);
        var emptyBody = LakePosition(false);
        var emptySource = new Rect(bodySource.X + emptyBadge.X - emptyBody.X,
            bodySource.Y + emptyBadge.Y - (emptyBody.Bottom - bodySource.Height), emptyBadge.Width, emptyBadge.Height);
        MatchScreenArt(Capture("01-lake-without-trophy"), lakeArt.Id, emptyBadge.X, emptyBadge.Y, 6, emptySource);

        Settle(1, [1, 0, 0, 0]); yield return true;
        MatchTrophy("02-lake-first-trophy", 1);
        Settle(2, [3, 3, 0, 0]); yield return true;
        MatchTrophy("03-lake-second-trophy", 2);
        Require(Game.FlipStructure(lake, CurrentTime) && Game.IsFlipped(lake), "turn the same placed lake using its mirrored footprint");
        yield return true;
        MatchTrophy("04-lake-second-trophy-mirrored", 2, mirrored: true);

        Key(KeyCode.Escape); yield return true;
        Require(!InManor && Storage.UserData.Read(saveKey) is { } bytes &&
            FarmGame.TryLoad(scene.Map, bytes, CurrentTime, out var restored) && restored.GetStructureId(lake) == lakeId &&
            restored.IsFlipped(lake) && restored.SpecialFishHistory.SequenceEqual(targets[1]) && restored.FishingTrophyDegree == 2,
            "the actual save restores both the lake facing and the exact catches for the second trophy");
        Tap(new(512, 686)); yield return true;
        Require(InManor, "re-enter the estate from the title");
        MatchTrophy("05-lake-second-trophy-reentered", 2, mirrored: true);
        Console.WriteLine($"Lake {lake}: four fishing trophy thresholds verified, first two trophies earned through pond settlements, lake-facing art matched and catch history read from disk.");
    }
}
