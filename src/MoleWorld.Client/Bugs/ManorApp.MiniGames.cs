using MoleWorld.Client.Bugs;
using MoleWorld.Client.Mining;
using MoleWorld.Client.Plow;
using WindEngine;
using WindEngine.Input;
using WindEngine.UI.Input;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private ArcadeBoard? board;
    private ArcadeAudio? boardAudio;
    private bool boardStarted, boardSettled;
    private int menuGame;
    private static readonly (string Icon, string Label)[] MenuGames =
        [("FishingGameIcon", "钓鱼"), ("FruitGameIcon", "切水果"), ("BugsGameIcon", "拍虫子"), ("MiningGameIcon", "挖矿石"),
         ("PlowGameIcon", "打木桩"), ("DivineGameIcon", "占卜"), ("WashroomGameIcon", "左左右右"), ("PaintingGameIcon", "涂鸦 · 单机补绘")];

    private static Rect GameCard(int i) => new(244 + i % 2 * 289, 264 + i % 4 / 2 * 213, 232, 206);

    private void BuildGameMenuControls()
    {
        var back = AddDialogButton(dialogButtons, new(674, 193, 106, 46), "返回", () => page = Page.Manor, focusable: false);
        var turn = AddDialogButton(dialogButtons, new(514, 193, 145, 46), "翻页", NextGamePage, focusable: false);
        var group = new UiNavigationGroup();
        int first = menuGame / 4 * 4;
        var cards = new ArtControl[Math.Min(4, MenuGames.Length - first)];
        for (int i = 0; i < cards.Length; ++i)
        {
            int index = first + i;
            var item = AddDialogButton(dialogButtons, GameCard(index), MenuGames[index].Label, () => EnterMenuGame(index));
            item.Navigation.Group = group;
            item.Navigation.TabIndex = i;
            item.FocusChanged += (_, selected) => { if (selected) menuGame = index; };
            cards[i] = item;
        }
        for (int i = 0; i < cards.Length; ++i)
        {
            var nav = cards[i].Navigation;
            nav.Left = nav.Right = cards[Math.Min(cards.Length - 1, i ^ 1)];
            nav.Up = nav.Down = cards[Math.Min(cards.Length - 1, i ^ 2)];
        }
        dialogButtons.Navigation.DefaultFocus = cards[menuGame - first];
        dialogButtons.CommandRequested = (context, command) => command switch
        {
            UiCommand.Back or UiCommand.Cancel => context.InputRouter.PressAndActivate(back),
            UiCommand.MoveNext or UiCommand.MovePrevious or UiCommand.PageUp or UiCommand.PageDown => context.InputRouter.PressAndActivate(turn),
            _ => false
        };
        dialogControls!.Root.RootNode.GamepadCommandRequested = (router, command) =>
            command == GamepadCommand.SecondaryAction && router.PressAndActivate(turn);
    }


    private void NextGamePage() => menuGame = menuGame < 4 ? 4 : 0;

    private void EnterMenuGame(int i)
    {
        menuGame = i;
        if (i < 5) OpenArcadeShortcut(i == 0 ? 5 : i);
        else if (i == 5) OpenDivine();
        else if (i == 6) OpenWashRoom();
        else if (i == 7) OpenPainting();
    }

    private void OpenBoard(Page destination)
    {
        string prefix = destination.ToString();
        using var metadata = new MemoryStream(content.Data(prefix + "_data"), false);
        var image = content.Arcade.Get(prefix + "_sheet");
        board = destination switch
        {
            Page.Bugs => BugGame.Load(metadata, image, manorLevel: Game.Level),
            Page.Mining => MiningGame.Load(metadata, image, manorLevel: Game.Level, goldenPick: Game.HasMiningPick),
            Page.Plow => PlowGame.Load(metadata, image, manorLevel: Game.Level),
            _ => throw new ArgumentOutOfRangeException(nameof(destination))
        };
        board.Practice = arcadePractice;
        board.ArcadeUi = new TimedArcadeUi(content);
        if (Audio != null && (!MusicMuted || !SoundMuted))
        {
            music?.Value.Pause();
            boardAudio = ArcadeAudio.Load(Resources, board);
            boardAudio.Play();
        }
        boardStarted = boardSettled = false;
        page = destination;
    }

    private void UpdateBoard(double dt)
    {
        if (board == null) return;
        if (board.HasPlayed && !boardStarted)
        {
            // An interrupted offline round can be replayed under its existing pending marker.
            boardStarted = page switch
            {
                Page.Bugs => Game.BugsPending || Game.BeginBugs(),
                Page.Mining => Game.MiningPending || Game.BeginMining(),
                Page.Plow => Game.PlowPending || Game.BeginPlow(),
                _ => false
            };
            SaveProgress();
        }
        board.Update(dt);
        if (boardStarted && !boardSettled && board.IsClosed)
        {
            int gameId = page == Page.Bugs ? 2 : page == Page.Mining ? 3 : 4;
            boardSettled = Game.CompleteArcadeRound(gameId, arcadeSite, arcadePractice, board.HitCount,
                board.RewardXp, board.RewardCoins, board.ClearedStage, board.CompletedRound, CurrentTime,
                confirmedReward: board.ConfirmedReward);
            SaveProgress();
        }
        if (!board.IsClosed) return;
        board = null;
        boardAudio?.Dispose();
        boardAudio = null;
        if (!MusicMuted) music?.Value.Resume();
        page = Page.Manor;
    }
}
