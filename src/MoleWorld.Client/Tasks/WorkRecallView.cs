using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Globalization;
using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Tasks;

/// <summary>The timed main-quest controls shared by the quest window and the resident roster.</summary>
internal sealed class WorkRecallView(ManorContent content, Action<int> onSettled, Action<int> playSound, Action openShellStore)
{
    internal static readonly Rect Button = QuestDialog.At(IpadUi.QuestUseVipButton,132,104);
    private ResidentMessageBox? prompt;
    private WorkRecallQuote? quoted;
    private bool needShells, focusButton;
    internal bool IsOpen => prompt != null;
    internal ResidentMessageBox? Prompt => prompt;
    internal bool ReturnToManor { get; private set; }

    internal void Reset()
    {
        prompt = null;
        quoted = null;
        focusButton = false;
        ReturnToManor = false;
    }

    internal void Update(FarmGame game)
    {
        // The main-village message box (scene tag 32) keeps the receipt underneath until dismissed.
        if (quoted is {} offer && game.ActiveQuestId != offer.QuestId) Reset();
    }

    internal static string Remaining(FarmGame game, int seconds) => game.FormatMessage($"剩余{seconds/3600}小时{seconds%3600/60}分{seconds%60}秒");

    internal void Draw(DrawingContext g, ManorHud hud, FarmGame game, DateTimeOffset now)
    {
        if (prompt != null) { prompt.Draw(g,hud,content); return; }
        if (game.QuoteWorkRecall(now) is {} current)
        {
            DrawPrice(g, content, current.Shells, IpadUi.QuestUseVipButton);

            if (focusButton) { g.Color = ManorHud.Cream; g.DrawRect(Button); }
        }
    }

    internal static void DrawPrice(DrawingContext g, ManorContent content, int shells, IpadUi.Placement button, int countOffset = 0)
    {
        QuestDialog.Image(g, content, "FieldQuick", button);
        var digits = content.Picture("IslandDispatchDigits");
        int x = IpadUi.QuestUseCount.X - (shells >= 10 ? 12 : 0);
        int y = ManorApp.Height - IpadUi.QuestUseCount.Y - countOffset - IpadUi.Font1Height;
        foreach (char digit in shells.ToString(CultureInfo.InvariantCulture))
        {
            g.DrawImage(digits, new Rect(x, y, IpadUi.Font1Width, IpadUi.Font1Height),
                new Rect((digit - '0') * IpadUi.Font1Width, 0, IpadUi.Font1Width, IpadUi.Font1Height));
            x += IpadUi.Font1Width;
        }
    }

    internal static ResidentMessageBox Confirmation(ManorContent content, int shells, bool shortage)
    {
        string body = content.Strings("IslandDispatchStrings")[shortage ? "NO_VIPGOLD_CONTENT" : "USE_VIPGOLD_CONTENT"];
        return ResidentMessageBox.Confirm(body.Replace("%d", shells.ToString(CultureInfo.InvariantCulture)));
    }

    internal bool Tap(Vector2 point, FarmGame game, DateTimeOffset now)
    {
        if (prompt != null) return true;
        if (!ManorHud.Inside(Button,point) || game.QuoteWorkRecall(now) is not {} current) return false;
        Open(current,game);
        return true;
    }

    internal bool Key(KeyCode key,FarmGame game,DateTimeOffset now)
    {
        if (prompt != null) return true;
        if (game.QuoteWorkRecall(now) is not {} current) return false;
        if (key == (KeyCode)'D') { Open(current,game); return true; }
        if (key is KeyCode.Right or KeyCode.Up) { focusButton = true; return true; }
        if (key is KeyCode.Left or KeyCode.Down) { focusButton = false; return true; }
        if (focusButton && key is KeyCode.Return or KeyCode.Space) { Open(current,game); return true; }
        return false;
    }

    internal void Open(FarmGame game, DateTimeOffset now)
    {
        if (game.QuoteWorkRecall(now) is {} quote) Open(quote, game);
    }

    private void Open(WorkRecallQuote quote,FarmGame game)
    {
        ReturnToManor = false;
        quoted = quote;
        needShells = game.BonusCurrency < quote.Shells;
        prompt = Confirmation(content, quote.Shells, needShells);
    }

    internal void Answer(bool accepted,FarmGame game,DateTimeOffset now)
    {
        var offer = quoted;
        bool shortage = needShells;
        Reset();
        playSound(accepted ? 37 : 38);
        if (!accepted || offer == null)
        {
            ReturnToManor = !game.CanClaimQuest;
            return;
        }
        if (shortage)
        {
            if (game.QuoteWorkRecall(now) != null)
                openShellStore();
            return;
        }
        long revision = game.Revision;
        int previousShells = game.BonusCurrency;
        game.RecallWorkers(offer.Value,now);
        if (game.Revision != revision) onSettled(previousShells - game.BonusCurrency);
    }
}
