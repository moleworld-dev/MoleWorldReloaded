using MoleWorld.Client.Bugs;
using MoleWorld.Client.Mining;
using MoleWorld.Client.Plow;
using WindEngine;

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
        AddDialogButton(dialogButtons, new(674, 193, 106, 46), "返回", () => page = Page.Manor, focusable: false);
        AddDialogButton(dialogButtons, new(514, 193, 145, 46), "翻页", NextGamePage, focusable: false);
        for (int i = menuGame / 4 * 4; i < Math.Min(MenuGames.Length, menuGame / 4 * 4 + 4); i++)
        {
            int index = i;
            AddDialogButton(dialogButtons, GameCard(index), MenuGames[index].Label, () => EnterMenuGame(index), focusable: false);
        }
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
