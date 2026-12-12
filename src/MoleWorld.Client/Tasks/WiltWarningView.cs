using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using MoleWorld.Client.Residents;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Tasks;

internal enum WiltWarningAction { None, Dismiss, Revive, OpenShellStore }

internal sealed class WiltWarningView
{
    private readonly ManorContent content;
    private readonly Action<int> playSound;
    private readonly string title, body, tip, useShell, noShell;
    private static readonly Rect Use = QuestDialog.At(IpadUi.QuestUseVipButton, 132, 104);
    private static readonly Color Ink = new(102, 0, 0), Rust = new(153, 51, 0);
    private ResidentMessageBox? prompt;
    private bool shortage, focusUse, keyboard, finished;
    internal bool IsPrompt => prompt != null;

    internal WiltWarningView(ManorContent content, Action<int> playSound)
    {
        this.content = content;
        this.playSound = playSound;
        var strings = content.Strings("FieldStrings");
        title = strings["WILT_WARN_TITLE"];
        body = strings["WILT_WARN_CONTENT"];
        tip = strings["WILT_WARN_TIP"];
        useShell = strings["USE_VIPGOLD_TO_REVIVE"];
        noShell = strings["NO_VIPGOLD_CONTENT"];
    }

    internal void Draw(DrawingContext g, ManorHud hud)
    {
        if (finished) return;
        if (prompt != null) { prompt.Draw(g, hud, content); return; }
        g.SetColorizeImages(false);
        QuestDialog.Image(g, content, "DialogBack", IpadUi.QuestBox);
        QuestDialog.Image(g, content, "StoryFace_meisen", IpadUi.QuestNpc);
        var heading = IpadUi.QuestTitle;
        hud.Text(g, title, heading.X - hud.TextWidth(title, IpadUi.QuestTopFontSize) / 2f,
            ManorApp.Height - heading.Y - heading.Height / 2, IpadUi.QuestTopFontSize, Ink);
        Write(body, IpadUi.QuestContent, IpadUi.QuestContentFontSize, Ink);
        Write(tip, IpadUi.WiltTips, IpadUi.QuestBottomFontSize, Rust);
        QuestDialog.Image(g, content, "QuestConfirm", IpadUi.QuestOkButton);
        QuestDialog.Image(g, content, "FieldQuick", IpadUi.QuestUseVipButton);
        int w = IpadUi.Font1Width, h = IpadUi.Font1Height;
        g.DrawImage(content.Picture("IslandDispatchDigits"), new Rect(IpadUi.QuestUseCount.X,
            ManorApp.Height - IpadUi.QuestUseCount.Y - h, w, h), new Rect(w, 0, w, h));
        if (keyboard) { g.SetColor(ManorHud.Cream); g.DrawRect(focusUse ? Use : QuestDialog.Ok); }

        void Write(string text, IpadUi.Placement p, int size, Color color) =>
            hud.Wrap(g, text, new Rect(p.X, ManorApp.Height - p.Y - p.Height / 2, p.Width, p.Height), size, color);
    }

    internal WiltWarningAction Tap(Vector2 point, int shells)
    {
        if (finished) return WiltWarningAction.None;
        if (prompt != null) return Answer(prompt.Tap(point), shells);
        keyboard = false;
        if (ManorHud.Inside(QuestDialog.Ok, point)) return Finish(WiltWarningAction.Dismiss, 37);
        if (ManorHud.Inside(Use, point)) Ask(shells);
        return WiltWarningAction.None;
    }

    internal WiltWarningAction Key(KeyCode key, int shells)
    {
        if (finished) return WiltWarningAction.None;
        if (prompt != null) return Answer(prompt.Key(key), shells);
        if (key is KeyCode.Back or KeyCode.Escape) return Finish(WiltWarningAction.Dismiss, 37);
        if (key is KeyCode.Up or KeyCode.Down or KeyCode.Left or KeyCode.Right or KeyCode.Tab)
        {
            keyboard = true;
            focusUse = key == KeyCode.Tab ? !focusUse : key is KeyCode.Up or KeyCode.Right;
        }
        if (key is KeyCode.Space or KeyCode.Return)
        {
            if (!focusUse) return Finish(WiltWarningAction.Dismiss, 37);
            Ask(shells);
        }
        return WiltWarningAction.None;
    }

    private void Ask(int shells)
    {
        playSound(37);
        shortage = shells < 1;
        prompt = ResidentMessageBox.Confirm(shortage ? noShell : useShell);
    }

    private WiltWarningAction Answer(bool? yes, int shells)
    {
        if (!yes.HasValue) return WiltWarningAction.None;
        if (!yes.Value) return Finish(WiltWarningAction.Dismiss, 38);
        if (shortage) return Finish(WiltWarningAction.OpenShellStore, 37);
        if (shells < 1) { Ask(shells); return WiltWarningAction.None; }
        return Finish(WiltWarningAction.Revive, 37);
    }

    private WiltWarningAction Finish(WiltWarningAction result, int sound)
    {
        finished = true;
        playSound(sound);
        return result;
    }
}
