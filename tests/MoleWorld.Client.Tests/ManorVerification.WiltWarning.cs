using WindEngine.Input;
using MoleWorld.Client;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? WiltSession { get; init; }

    private IEnumerable<bool> VerifyWiltWarning(string session)
    {
        if (session == "wilt-warning-shortage")
        {
            foreach (bool frame in VerifyWiltShortage()) yield return frame;
            yield break;
        }
        Tile spinach = new(86, 15), potato = new(84, 12), cabbage = new(94, 9);
        var start = new DateTimeOffset(2026, 1, 8, 23, 59, 58, TimeSpan.FromHours(8));
        var payment = start.AddSeconds(8);
        bool first = session == "wilt-warning", last = session == "wilt-warning-reload";
        testTime = first ? start : last ? payment.AddSeconds(599) : payment;
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        string checkpoint = Path.Combine(runRoot, "wilt-balances.txt");

        if (first)
        {
            PrepareResidentCampaign();
            var farm = FarmGame.CreateEstate(scene.Map, testTime, [
                new(spinach, FarmGame.LandId, FarmGame.SpinachId, 4, 307),
                new(potato, FarmGame.LandId, FarmGame.PotatoId, 4, 897),
                new(cabbage, FarmGame.LandId, 3004, 4, 0)]);
            Require(farm.BeginFishing() && farm.CompleteFishing(1, 207250), "prepare a level-18 estate below the non-wilting membership tier");
            farm.UpdateAchievements(0);
            foreach (var achievement in ManorAchievements.All) farm.ReadAchievement(achievement.Id);
            Storage.UserData.Write("manor/home.bin", farm.Save());
            Storage.UserData.Write("manor/home-level.bin", BitConverter.GetBytes(farm.Level));
        }
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        Require(Game.Level == 18 && Game.GetPlantId(cabbage) == 3004, "opened the same home estate and growing control field");

        void CheckUncollected(int[] baseline, bool paid)
        {
            Require(Game.BonusCurrency == baseline[0] - (paid ? 1 : 0) && Game.Coins == baseline[1] &&
                Game.Experience == baseline[2] && Game.Harvested == baseline[3] &&
                Game.Spinach == baseline[4] && Game.Potatoes == baseline[5] &&
                Game.SecondsUntilMature(cabbage, CurrentTime) == 3600 - (int)(CurrentTime - start).TotalSeconds,
                "only an accepted one-shell payment changes the wallet; neither rewards nor the healthy field advance early");
        }

        if (first)
        {
            Require(!InWiltWarning && !InWiltConfirmation && Game.WitheredCropCount(testTime) == 0 &&
                Game.GetPlot(spinach, testTime) == CropStage.Mature && Game.GetPlot(potato, testTime) == CropStage.Mature,
                "two ripe fields enter their final three seconds on screen");
            int? dailyId = Game.CurrentDailyQuest?.Id;
            var firstDay = Game.DailyDate;
            Require(dailyId.HasValue && MasonPromptWorld.HasValue,
                $"Mason offers today's commission on entry (quest={dailyId}, flag={MasonPromptWorld}, manor={InManor})");
            Tap(RevealMason(scene));
            yield return true;
            Require(!InManor && !InWiltWarning && MasonAction == 3, "a healthy manor opens Mason's commission with his greeting");
            MatchScreenArt(Capture("mason-daily-before-wilting"), "StoryFace_meisen", 31, 527, 8);
            Key(KeyCode.Escape);
            base.OnUpdate(TimeSpan.FromSeconds(53d / 24));
            yield return true;
            Require(InManor && Game.CurrentDailyQuest?.Id == dailyId && !Game.DailyQuestAccepted,
                "closing the offer keeps today's assignment available");
            testTime = start.AddSeconds(4);
            base.OnUpdate(TimeSpan.FromMilliseconds(100));
            yield return true;
            Require(Game.DailyDate == firstDay.AddDays(1) && Game.CurrentDailyQuest != null,
                "the next day's commission is ready at midnight without reopening Mason's page");
            Require(!InWiltWarning && !InWiltConfirmation && Game.WitheredCropCount(testTime) == 2 &&
                MasonPromptWorld.HasValue, "foreground wilting puts an exclamation mark over Mason");
            int[] baseline = [Game.BonusCurrency, Game.Coins, Game.Experience, Game.Harvested, Game.Spinach, Game.Potatoes];
            File.WriteAllLines(checkpoint, baseline.Select(x => x.ToString()));
            Vector2 point = RevealMason(scene);
            yield return true;
            Capture("mason-wilt-flag");
            Tap(point);
            yield return true;
            Require(InWiltWarning && !InWiltConfirmation, "touching Mason while the flag is visible opens WiltWarningLayer");
            Require(MasonAction == 3 && (Audio == null || new[] { 170, 171, 172, 205 }.Any(PlayingFarmSound)),
                "Mason greets the player with his original action eight and one of his four voices.");
            int[] panel = Capture("wilt-warning-price");
            MatchScreenArt(panel, "StoryFace_meisen", 31, 527, 8);
            MatchScreenArt(panel, "QuestConfirm", 832, 677, 8);
            MatchScreenArt(panel, "FieldQuick", 824, 536, 8);
            MatchScreenArt(panel, "IslandDispatchDigits", 855, 594, 8, new Rect(24, 0, 24, 24));
            Tap(new(893, 703));
            yield return true;
            Require(!InWiltWarning && !InWiltConfirmation && Game.WitheredCropCount(testTime) == 2, "the explanation's OK closes it for free");
            CheckUncollected(baseline, false);
            base.OnUpdate(TimeSpan.FromSeconds(53d / 24)); yield return true;
            Require(MasonAction is 2 or 4, "Mason resumes his map pose at the end of his 53-tick greeting.");
            Tap(RevealMason(scene));
            Tap(new(890, 588));
            yield return true;
            Require(InWiltConfirmation, "using the one-shell button replaces the explanation with a confirmation");
            int[] prompt = Capture("wilt-shell-confirmation");
            MatchScreenArt(prompt, "TravelConfirm", 386, 438, 8);
            MatchScreenArt(prompt, "TravelCancel", 551, 438, 8);
            Tap(new(612, 464));
            yield return true;
            Require(!InWiltWarning && !InWiltConfirmation && Game.WitheredCropCount(testTime) == 2, "cancel returns to the manor with both withered crops");
            CheckUncollected(baseline, false);
            Console.WriteLine($"Mason offered commission {dailyId} on entry and {Game.CurrentDailyQuest?.Id} after midnight. Withered crops took priority at ({point.X:F0},{point.Y:F0}). Dismissing the 1-shell offer kept both crops, {baseline[0]} shells, {baseline[1]} beans and {baseline[2]} XP.");
            yield break;
        }

        int[] saved = File.ReadAllLines(checkpoint).Select(int.Parse).ToArray();
        if (last)
        {
            Require(!InWiltWarning && !InWiltConfirmation && Game.BonusCurrency == saved[0] - 1 &&
                Game.Coins == saved[1] + 1 && Game.Experience == saved[2] + 1 && Game.Harvested == saved[3] + 1 &&
                Game.Spinach == saved[4] + 1 && Game.Potatoes == saved[5] && Game.GetPlot(spinach, testTime) == CropStage.Empty &&
                Game.GetPlot(potato, testTime) == CropStage.Mature && Game.WitheredCropCount(testTime) == 0,
                "cold load retains the paid shell, single spinach harvest and still-ripe unharvested potato at +599 seconds");
            Capture("revived-potato-cold-load");
            testTime = payment.AddSeconds(600);
            base.OnUpdate(TimeSpan.FromMilliseconds(50));
            yield return true;
            Require(!InWiltWarning && Game.WitheredCropCount(testTime) == 1 && Game.GetPlot(potato, testTime) == CropStage.Withered &&
                Game.BonusCurrency == saved[0] - 1 && Game.Potatoes == saved[5], "the restored potato keeps its full ten-minute harvest window");
            Console.WriteLine($"Cold reload: {Game.BonusCurrency} shells, {Game.Coins} beans, {Game.Experience} XP, {Game.Spinach} spinach. Potato remained ripe at +599s and wilted at +600s without another charge.");
            yield break;
        }

        for (int i = 0; i < 30 && !InWiltWarning; i++) yield return true;
        Require(InWiltWarning && !InWiltConfirmation && Game.WitheredCropCount(testTime) == 2, "loading the already-withered save opens the warning automatically");
        CheckUncollected(saved, false);
        Tap(new(890, 588));
        Require(InWiltConfirmation, "the automatic warning still requires explicit payment");
        Tap(new(447, 464));
        yield return true;
        Require(!InWiltWarning && !InWiltConfirmation && Game.WitheredCropCount(testTime) == 0 &&
            Game.GetPlot(spinach, testTime) == CropStage.Mature && Game.GetPlot(potato, testTime) == CropStage.Mature,
            "one confirmation restored both crops to the ripe stage");
        CheckUncollected(saved, true);
        Capture("both-fields-revived");
        Rect flag = CropFlagAt(spinach);
        Tap(new(flag.X + flag.Width / 2, flag.Y + flag.Height / 2));
        yield return true;
        Require(Game.GetPlot(spinach, testTime) == CropStage.Empty && Game.GetPlot(potato, testTime) == CropStage.Mature &&
            Game.Harvested == saved[3] + 1 && Game.Spinach == saved[4] + 1 && Game.Potatoes == saved[5] &&
            Game.Coins == saved[1] + 1 && Game.Experience == saved[2] + 1 && Game.BonusCurrency == saved[0] - 1,
            "only tapping the spinach harvest flag grants one bean, one XP and one spinach");
        Console.WriteLine($"Cold arrival automatically opened the warning. {saved[0]} -> {Game.BonusCurrency} shells restored both crops. Separate spinach harvest: beans {saved[1]} -> {Game.Coins}, XP {saved[2]} -> {Game.Experience}, inventory {saved[4]} -> {Game.Spinach}. Potato remained ripe.");
    }

    private IEnumerable<bool> VerifyWiltShortage()
    {
        var site = new Tile(86, 15);
        PrepareResidentCampaign();
        using var art = new ManorContent(Resources);
        var scene = ManorScene.Load(art.Data("Manor_home"));
        var farm = FarmGame.CreateEstate(scene.Map, CurrentTime,
            [new(site, FarmGame.LandId, FarmGame.SpinachId, 4, 311)]);
        Storage.UserData.Write("manor/home.bin", farm.Save());
        Tap(new(512, 686));
        if (InCampaign) Key(KeyCode.Escape);
        for (int i = 0; i < 20 && !InWiltWarning; i++) yield return true;
        Require(InWiltWarning && Game.BonusCurrency == 0,
            $"a new estate with no shells can read Mason's warning (open={InWiltWarning}, shells={Game.BonusCurrency}, wilted={Game.WitheredCropCount(CurrentTime)})");
        Tap(new(890, 588));
        yield return true;
        Require(InWiltConfirmation, "show the insufficient-shell offer");
        Capture("wilt-no-shells");
        Tap(new(447, 464));
        yield return true;
        Require(!InManor && !InWiltWarning && Game.BonusCurrency == 0 &&
            Game.GetPlot(site, CurrentTime) == CropStage.Withered, "the offline earning route leaves the withered crop and wallet untouched");
        MatchScreenArt(Capture("wilt-offline-quest"), "QuestConfirm", 832, 677, 8);
        Tap(new(893, 703));
        Require(InManor && Game.ActiveQuestId == 1 && !Game.CanClaimQuest,
            "the displayed first manor quest dismisses normally without a reward");
        Console.WriteLine("With zero shells the paid action opened the offline quest book. The crop stayed wilted and no currency was taken.");
    }

    private Vector2 RevealMason(ManorScene scene)
    {
        Vector2 ScreenPoint()
        {
            if (MasonPromptWorld == null || MasonTouchWorld is not {} body)
                throw new InvalidOperationException("Mason or his flag disappeared.");
            return body - scene.Center(scene.Map.Spawn) + ToScreen(scene.Map.Spawn);
        }
        for (int i = 0; i < 24; i++)
        {
            Vector2 p = ScreenPoint();
            if (p.X is >= 135 and <= 880 && p.Y is >= 85 and <= 630) return p;
            Vector2 from = new(512, 390);
            Vector2 to = from + Vector2.Clamp(from - p, new(-340, -220), new(340, 220));
            SweepTouch(from, InputTouchState.Pressed);
            SweepTouch(to, InputTouchState.Moved);
            SweepTouch(to, InputTouchState.Released);
            if (ScreenPoint() == p) return p;
        }
        throw new InvalidOperationException("Could not scroll the actual manor map to Mason.");
    }
}
