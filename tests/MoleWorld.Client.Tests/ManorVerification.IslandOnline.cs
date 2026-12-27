using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using WindEngine.Input;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandOnline(string session, Action travel)
    {
        bool locked = session == "island-online-locked", reload = session == "island-online-reload";
        int opening = IslandStoryLevelXp(locked ? 19 : 20);
        if (!reload)
        {
            using var content = new ManorContent(Resources);
            var map = JsonSerializer.Deserialize(content.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)!;
            Require(Game.BeginFishing() && Game.CompleteFishing(1, opening - Game.Experience), "Unlock island");
            var seed = new GoldenIslandGame(map, null, Game.Experience, () => CurrentTime.ToUnixTimeSeconds());
            foreach (var medal in seed.Achievements) seed.State.MedalDates[medal.Id] = CurrentTime.ToUnixTimeSeconds();
            seed.State.Coins = 95000;
            seed.State.HasCollected = true;
            seed.State.Story = new() { LastQuestChapter = 2, ReadLevelChapter = true };
            InstallIslandFixture(seed.State);
        }
        if (session == "island-online-en")
        {
            Loop.Post(() => ResizeHudWindow!(1248,600));
            for (int i = 0; i < 90 && Viewport.Transform.OffsetX == 0; i++) yield return true;
            yield return true;
        }
        travel();
        yield return true;
        var view = ActiveIslandView!;
        void Gift()
        {
            var b = view.OnlineGiftButton;
            Tap(new(b.X + b.Width/2, b.Y + b.Height/2));
            Require(view.InOnlineRewards && !view.ShowingMap, "Tap the island gift in the current safe viewport");
        }
        var openMap = Capture("island-gift", presented: true);
        if (locked)
        {
            MatchScreenArt(openMap, "HudFriends", 15, 664, 6);
            view.Update(21.4);
            yield return true;
            var hidden = Capture("island-idle", presented: true);
            Require(Changed(openMap, hidden, new(15, 664, 129, 104)) > 5000 &&
                Changed(openMap, hidden, new(880, 664, 129, 104)) > 5000 &&
                Changed(openMap, hidden, new(4, 0, 223, 146)) > 15000, "The directory, hammer and board slide away together");
            Tap(new(945,717));
            Require(view.ShowingMap && !view.InIslandStore, "Hidden build button must leave no tap target");
            view.Update(.35);
            yield return true;
            var restored = Capture("island-awake", presented: true);
            MatchScreenArt(restored, "HudFriends", 15, 664, 6);
            MatchScreenArt(restored, "HudBuild", 880, 664, 6);
        }
        if (session == "island-online-en") Require(view.OnlineGiftButton.X > 900, "Gift follows wide viewport");
        Gift();
        yield return true;
        if (locked)
        {
            Capture("island-online-locked", presented: true);
            Tap(new(520,464));
            Require(view.ShowingMap && ReadAccountIsland().OnlineReward == null && Game.Coins == 95000,
                "VIP 3 gets the notice and returns to the island");
            Key(KeyCode.Back);
            Require(InManor, "Device back exits the island");
            yield break;
        }
        if (reload)
        {
            Capture("island-online-reload", presented: true);
            Require(ReadAccountIsland().OnlineReward?.Items is [702] && Game.Coins == 95200,
                "The second session sees only the unclaimed XP");
            Tap(new(318,340));
            yield return true;
            Require(view.ShowingMap && Game.Experience == opening + 100 && Game.Coins == 95200 &&
                ReadAccountIsland().OnlineReward == null, "The last card closed the board and saved the estate wallet");
            Gift();
            yield return true;
            Capture("island-online-next", presented: true);
            Key(KeyCode.Escape);
            Require(view.ShowingMap, "Exit the new countdown");
            yield break;
        }

        Capture("island-online-timer", presented: true);
        OnActiveChanged(false);
        base.OnUpdate(TimeSpan.FromMinutes(10));
        OnActiveChanged(true);
        shopTestTime = shopTestTime.AddMinutes(10);
        Tap(new(318,340));
        yield return true;
        Capture("island-online-early", presented: true);
        Require(Game.Coins == 95000 && ReadAccountIsland().OnlineReward == null, "No background time, no offline credit");
        Tap(new(520,464));
        Require(view.InOnlineRewards, "Early notice returns to the preview");
        view.Update(300);
        yield return true;
        Capture("island-online-ready", presented: true);
        Tap(new(318,340));
        Tap(new(318,340));
        yield return true;
        Capture("island-online-partial", presented: true);
        Require(Game.Coins == 95200 && Game.Experience == opening && ReadAccountIsland().OnlineReward?.Items is [702],
            "First gift paid once, no click through");
        Tap(new(778,236));
        Require(view.ShowingMap && ReadAccountIsland().OnlineReward?.Items is [702], "Dismiss only the board");
        Key(KeyCode.Escape);
        Require(InManor, "Return without forfeiting the second gift");
    }
}
