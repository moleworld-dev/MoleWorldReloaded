using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool YaliGiftSession { get; init; }

    private IEnumerable<bool> VerifyYaliGift()
    {
        const string estateKey = "manor/home.bin";
        const int cooldownSeconds = 43_200;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        Require(Storage!.UserData.Read(estateKey) == null, "the Yali scenario needs an unused data directory");
        var objects = scene.InitialObjects.Select(item => item.Id == FarmGame.LandId ? item with { Crop = 0 } : item);
        var seed = FarmGame.CreateEstate(scene.Map, testTime, objects);
        seed.UpdateAchievements(0);
        foreach (var medal in ManorAchievements.All) seed.ReadAchievement(medal.Id);
        typeof(FarmGame).GetProperty(nameof(FarmGame.Experience))!.SetValue(seed, 150);
        Storage.UserData.Write(estateKey, seed.Save());
        Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(seed.Level));

        void At(DateTimeOffset time)
        {
            testTime = time;
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
        }

        FarmGame ReadSavedEstate()
        {
            byte[]? bytes = Storage.UserData.Read(estateKey);
            if (bytes != null && FarmGame.TryLoad(scene.Map, bytes, testTime, out var disk)) return disk;
            throw new InvalidOperationException("the actual manor save must load after Yali's gift interaction");
        }

        Vector2 ReachYali()
        {
            Vector2 Position() => YaliScreenPosition ?? throw new InvalidOperationException("Yali is missing from the home manor.");
            bool Touchable(Vector2 at) => at.X is > 190 and < 870 && at.Y is > 150 and < 710;
            for (int i = 0; i < 20 && !Touchable(Position()); i++)
            {
                Vector2 from = new(512, 400);
                Vector2 to = from + Vector2.Clamp(from - Position(), new(-340, -220), new(340, 220));
                SweepTouch(from, InputTouchState.Pressed);
                SweepTouch(to, InputTouchState.Moved);
                SweepTouch(to, InputTouchState.Released);
            }
            Vector2 at = Position();
            Require(InManor && Touchable(at), $"Yali is directly touchable after scrolling the real map, at {at}");
            return at;
        }

        void TouchYali()
        {
            Vector2 pos = ReachYali();
            SweepTouch(pos, InputTouchState.Pressed);
            SweepTouch(pos, InputTouchState.Released);
        }

        void CheckPrompt(int[] frame, string asset, string label)
        {
            Vector2 center = YaliPromptScreenPosition ?? throw new InvalidOperationException($"Missing {label}.");
            var image = art.Picture(asset);
            int w = (int)MathF.Round(image.Width * .8f), h = (int)MathF.Round(image.Height * .8f);
            MatchMapArt(art, frame, new(asset, new(0, 0, image.Width, image.Height)),
                new((int)MathF.Round(center.X - w * .5f), (int)MathF.Round(center.Y - h * .5f), w, h), null, label);
        }

        int OpenGiftPreview()
        {
            TouchYali();
            int id = Game.PendingYaliGift ?? 0;
            Require(InManor && EditingObject && ManorCatalog.Default.FindItem(id) is {} item &&
                (item.Type == 17 || item.Field("rest_place") == 6) && item.CostGold < 1000,
                $"touching the gift-ready actor opens a placement directly, with an original food-table item ({id})");
            return id;
        }

        DateTimeOffset firstDue = testTime.AddSeconds(cooldownSeconds);
        Tap(new(512, 686)); yield return true;
        base.OnActiveChanged(true);
        Require(InManor && YaliScreenPosition.HasValue && YaliPromptScreenPosition == null && !Game.CanReceiveYaliGift(testTime),
            "a fresh home manor has Yali but the original initial cooldown has not expired");
        ReachYali(); yield return true;
        MatchActorFrame(art, Capture("01-yali-in-home-manor"), YaliScreenFoot!.Value, "Actor_yali_data", "Actor_yali", [0, 2]);
        TouchYali(); yield return true;
        Require(InManor && !EditingObject && !Game.CanReceiveYaliGift(testTime), "touching Yali during cooldown is an ordinary greeting");
        MatchActorFrame(art, Capture("01a-yali-ordinary-greeting"), YaliScreenFoot!.Value, "Actor_yali_data", "Actor_yali", [1, 3]);
        if (Audio != null)
            Require(new[] { 19, 20, 173, 174, 175, 211, 218 }.Any(PlayingFarmSound), "the ordinary greeting uses an original Yali sound");
        for (int render = 0; render < 40; render++) base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;

        At(firstDue.AddMilliseconds(-1)); yield return true;
        Require(!Game.IsYaliGiftPromptReady(testTime) && YaliPromptScreenPosition == null, "no gift appears a millisecond before the twelve-hour deadline");
        At(firstDue); yield return true;
        Require(Game.IsYaliGiftPromptReady(testTime) && !Game.CanReceiveYaliGift(testTime) && YaliPromptScreenPosition.HasValue,
            "Yali's gift flag first appears at exactly twelve hours, before the strict gift threshold");
        ReachYali(); yield return true;
        CheckPrompt(Capture("02-yali-gift-ready"), "YaliGiftPrompt", "original Yali gift prompt");
        At(firstDue.AddMilliseconds(1)); yield return true;
        Require(Game.CanReceiveYaliGift(testTime), "the first millisecond beyond twelve hours enables gift placement");
        int beans = Game.Coins, shells = Game.BonusCurrency, xp = Game.Experience;
        int cancelled = OpenGiftPreview();
        int oldOwned = Game.OwnedCount(cancelled), oldStored = Game.StoredCount(cancelled);
        yield return true;
        if (Audio != null) Require(PlayingFarmSound(21), "the food greeting plays original Yali gift sound 21");
        var cancelTool = EditToolRect(2);
        int[] firstPreview = Capture("03-yali-gift-preview-cancel");
        MatchScreenArt(firstPreview, "FieldDelete", cancelTool.X, cancelTool.Y, 8);
        MatchActorFrame(art, firstPreview, YaliScreenFoot!.Value, "Actor_yali_data", "Actor_yali", [4]);
        TapEditTool(2); yield return true;
        var nextDue = testTime.AddSeconds(cooldownSeconds);
        Require(InManor && !EditingObject && Game.PendingYaliGift == null && !Game.CanReceiveYaliGift(testTime) && YaliPromptScreenPosition == null &&
            Game.OwnedCount(cancelled) == oldOwned && Game.StoredCount(cancelled) == oldStored && Game.Coins == beans &&
            Game.BonusCurrency == shells && Game.Experience == xp, "cancel returns to the manor and starts the cooldown without any grant");
        var cancelledDisk = ReadSavedEstate();
        Require(!cancelledDisk.IsYaliGiftPromptReady(nextDue.AddMilliseconds(-1)) && cancelledDisk.IsYaliGiftPromptReady(nextDue) &&
            !cancelledDisk.CanReceiveYaliGift(nextDue) && cancelledDisk.CanReceiveYaliGift(nextDue.AddMilliseconds(1)) &&
            cancelledDisk.OwnedCount(cancelled) == oldOwned && cancelledDisk.StoredCount(cancelled) == oldStored,
            "the disk save preserves the cancelled gift's full cooldown without storing the item");
        Key(KeyCode.Escape); yield return true;
        Tap(new(512, 686)); yield return true;
        Require(InManor && YaliScreenPosition.HasValue && YaliPromptScreenPosition == null && !Game.CanReceiveYaliGift(testTime),
            "re-entering home keeps the resident present and the cancelled reward unavailable");
        // The greeting advances on each fixed update, including updates between two displayed frames.
        for (int render = 0; render < 32; render++) base.OnUpdate(TimeSpan.FromMilliseconds(100));
        yield return true;

        At(nextDue.AddMilliseconds(1)); yield return true;
        Require(Game.CanReceiveYaliGift(testTime) && YaliPromptScreenPosition.HasValue, "the next twelve-hour boundary makes a new gift available");
        int received = OpenGiftPreview();
        var gift = ManorCatalog.Default.FindItem(received)!;
        int priorCount = Game.OwnedCount(received), priorStored = Game.StoredCount(received);
        Tile destination = (from x in Enumerable.Range(0, Game.Map.Width)
                            from y in Enumerable.Range(0, Game.Map.Height)
                            let cell = new Tile(x, y)
                            where InMapView(ToScreen(cell)) && Game.CanPlaceYaliGift(cell)
                            orderby Vector2.DistanceSquared(ToScreen(cell), new Vector2(590, 450))
                            select cell).First();
        if (PreviewTile is {} from && from != destination) DragBuilding(from, destination);
        Require(PreviewTile == destination, "the gift preview moves to a free map tile");
        yield return true;
        var acceptTool = EditToolRect(0);
        MatchScreenArt(Capture("04-yali-gift-preview-place"), "EditConfirm", acceptTool.X, acceptTool.Y, 8);
        var cameraBeforeTap = ManorCameraReference();
        int available = Game.AvailableResidentCount;
        TapEditTool(0); yield return true;
        Require(InManor && !EditingObject && Game.GetLand(destination) == LandStage.Ready && Game.GetStructureId(destination) == received &&
            Game.OwnedCount(received) == priorCount + 1 && Game.StoredCount(received) == priorStored &&
            Game.Coins == beans && Game.BonusCurrency == shells && ManorCameraReference() == cameraBeforeTap &&
            Game.Experience == xp && Game.PendingYaliGift == null && !Game.CanReceiveYaliGift(testTime) && YaliPromptScreenPosition == null,
            "the free gift is placed exactly once, grants no XP yet and starts a new cooldown without a warehouse grant");
        Capture("05-yali-gift-placed");
        var placedDisk = ReadSavedEstate();
        var afterPlacement = testTime.AddSeconds(cooldownSeconds);
        Require(placedDisk.GetStructureId(destination) == received && placedDisk.OwnedCount(received) == priorCount + 1 &&
            placedDisk.StoredCount(received) == priorStored && !placedDisk.CanReceiveYaliGift(afterPlacement) &&
            placedDisk.CanReceiveYaliGift(afterPlacement.AddMilliseconds(1)), "the saved object and replacement cooldown survive an actual disk read");
        bool sawEating = false;
        for (int step = 0; step < 350 && Game.GetStructureId(destination) == received; step++)
        {
            testTime = testTime.AddMilliseconds(200);
            base.OnUpdate(TimeSpan.FromMilliseconds(200));
            yield return true;
            if (!sawEating && YaliFoodResidents.FirstOrDefault(worker => worker.Site == destination) is { Action: 8 } eater)
            {
                Require(eater.Item == received && Game.GetStructureId(destination) == received && Game.IsWalkBlocked(destination) &&
                    Game.Experience == xp && Game.AvailableResidentCount == available - 1, "the food remains occupied and unpaid while a resident eats it");
                Vector2 diner = eater.Position - scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
                MatchActorFrame(art, Capture("06-yali-food-eating"), diner, "Actor_mole_data", "Actor_mole", [8]);
                sawEating = true;
            }
        }
        yield return true;
        Require(sawEating && Game.GetStructureId(destination) == 0 && !Game.IsWalkBlocked(destination) && Game.OwnedCount(received) == priorCount &&
            Game.Experience == xp + gift.RewardExperience && Game.AvailableResidentCount == available &&
            Game.Coins == beans && Game.BonusCurrency == shells && ReadSavedEstate().Experience == Game.Experience,
            "an idle resident eats the food once, removes it, and saves only its original XP reward");
        Capture("07-yali-food-eaten");
        Key(KeyCode.Tab); yield return true;
        Key((KeyCode)'A'); yield return true;
        Tap(new(725, 550)); yield return true;
        Require(Game.EventOpen(ManorEvent.Whale) && !Game.EventAccepted(ManorEvent.Whale),
            "the existing activity board opens the seasonal whale assignment without dispatch");
        Key(KeyCode.Escape); yield return true;
        Require(InManor && !Game.CanReceiveYaliGift(testTime) && YaliPromptScreenPosition.HasValue,
            "enrolling shows the distinct event prompt while the food gift cools down");
        ReachYali(); yield return true;
        CheckPrompt(Capture("08-yali-whale-prompt"), "HudQuest", "original Yali activity prompt");
        TouchYali(); yield return true;
        Require(!InManor && !InMainQuestDialog && Game.PendingYaliGift == null &&
            Game.EventOpen(ManorEvent.Whale) && !Game.EventAccepted(ManorEvent.Whale) && Game.Experience == xp + gift.RewardExperience,
            "touching Yali opens the whale event assignment and neither dispenses another gift nor starts its shared dispatch");
        MatchScreenArt(Capture("09-yali-whale-assignment"), "QuestDispatch", 811, 592, 8);
        Console.WriteLine($"Yali 93: normal first greeting, prompt at 43,200 seconds and gift after +1ms, cancelled item {cancelled} and saved cooldown. " +
            $"Reentered the manor, then placed {gift.Name} ({received}) at {destination} for zero beans and shells. " +
            $"The map item and cooldown reload, and a resident eating it awards {gift.RewardExperience} XP exactly once. " +
            "While the gift cooled down, Yali's event marker opened the enrolled whale assignment without dispatching.");
    }
}
