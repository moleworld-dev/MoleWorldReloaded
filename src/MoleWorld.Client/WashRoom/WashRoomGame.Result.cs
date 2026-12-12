using WindEngine.Graphics.Drawing;
using WindEngine;

namespace MoleWorld.Client.WashRoom;

public sealed partial class WashRoomGame
{
    internal bool CanConfirmResult => People > 0;
    internal int ResultRating => People >= 70 ? 3 : People >= 15 ? 2 : People > 0 ? 1 : 0;
    private double resultAge;

    internal static Rect ResultCloseBounds(Rect view) => TimedArcadeUi.FrameCloseBounds(view);
    internal static Rect ResultConfirmBounds(Rect view) => TimedArcadeUi.FrameConfirmBounds(view);

    private IEnumerable<(Rect Bounds, string Label, Action Activate)> ResultControls(Rect view)
    {
        yield return (ResultCloseBounds(view), "关闭", CloseResult);
        if (CanConfirmResult) yield return (ResultConfirmBounds(view), "确认", ConfirmResult);
    }

    private void ConfirmResult()
    {
        if (screen != Screen.Result || !CanConfirmResult) return;
        Sound?.Invoke(37);
        screen = Screen.Closed;
    }

    private void CloseResult()
    {
        if (screen != Screen.Result) return;
        Sound?.Invoke(38);
        screen = Screen.Closed;
    }

    private void AdvanceResult(float seconds)
    {
        // AchivementLayer schedules one cue, 63 minus the zero-based rating.
        if (resultAge < 1 && resultAge + seconds >= 1 && ResultRating > 0)
            Sound?.Invoke(64 - ResultRating);
        resultAge += seconds;
    }

    private void DrawResult(DrawingContext g, ManorHud hud, ManorContent content, Rect view, Rect controlsViewport)
    {
        const int width = 1024, height = 768;
        var ui = ArcadeUi ??= new TimedArcadeUi(content);
        ui.DrawFrame(g, width, height, 8, true, !CanConfirmResult, viewport: view, controlsViewport: controlsViewport);
        ui.DrawSprite(g, width, height, "mg_outputback", 610, 404.5f);

        // The original commander sits 40 pixels left of the inherited character origin.
        Rect commander = frames["commander"];
        g.DrawImage(atlas, new Rect(60, 293, commander.Width, commander.Height), commander);

        // WashRoomAchievement uses the shared reward panel's XP and coin rows even at zero score.
        hud.Text(g, Practice ? "练习模式" : "总获得", 560, 360, 32, new Color(102, 0, 0));
        ui.DrawSprite(g, width, height, "gold", 498, 445.5f);
        ui.DrawNumber(g, width, height, Practice ? 0 : RewardCoins, 667, 433);
        ui.DrawSprite(g, width, height, "xp", 503, 500.5f);
        ui.DrawNumber(g, width, height, Practice ? 0 : RewardXp, 667, 488);
        if (ResultRating > 0) ui.DrawResultBadge(g, width, height, ResultRating, resultAge);
    }
}
