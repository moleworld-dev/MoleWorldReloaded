using Vector2 = System.Numerics.Vector2;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Geometry;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;

namespace MoleWorld.Client;

internal enum ArcadeControlScreen { None, Choose, Play, Pause, Result, PracticeResult }

internal sealed class ArcadeControls
{
    private readonly UiPanelNode panel = new();
    private readonly UiInputRouter input;
    private readonly UiButtonNode close, confirm, pause, resume, exit;
    private readonly List<UiButtonNode> chooseButtons = [];
    private ArcadeControlScreen? screen;
    private bool tracking;
    private Vector2 previous;

    internal ArcadeControls(Action back, Action settle, Action quit, Action? resumeRound = null,
        UiRect? pauseBounds = null, UiRect? resumeBounds = null, UiRect? exitBounds = null)
    {
        close = Add(new(945, 10, 69, 69), "关闭", back);
        confirm = Add(new(892, 706, 122, 52), "结算", settle);
        pause = Add(pauseBounds ?? new(10, 10, 55, 55), "暂停", back);
        resume = Add(resumeBounds ?? new(360, 433, 144, 52), "继续", resumeRound ?? back);
        exit = Add(exitBounds ?? new(520, 433, 144, 52), "退出", quit);
        resume.Focusable = exit.Focusable = true;
        resume.Navigation.Left = exit.Navigation.Left = resume;
        resume.Navigation.Right = exit.Navigation.Right = exit;
        input = new(panel);
    }

    internal void AddChoose(UiRect bounds, string label, Action activate) => chooseButtons.Add(Add(bounds, label, activate));

    private UiButtonNode Add(UiRect bounds, string label, Action activate) => panel.Add(new UiButtonNode
    {
        Layout = UiLayoutSpec.Absolute(bounds.X, bounds.Y, bounds.Width, bounds.Height),
        AccessibleName = label,
        Focusable = false,
        Activated = _ => activate()
    });

    private void Show(ArcadeControlScreen next)
    {
        if (screen == next) return;
        screen = next;
        close.Visible = screen is ArcadeControlScreen.Choose or ArcadeControlScreen.Result or ArcadeControlScreen.PracticeResult;
        confirm.Visible = screen == ArcadeControlScreen.Result;
        pause.Visible = screen == ArcadeControlScreen.Play;
        resume.Visible = exit.Visible = screen == ArcadeControlScreen.Pause;
        foreach (UiButtonNode button in chooseButtons) button.Visible = screen == ArcadeControlScreen.Choose;
        panel.Measure(new(1024, 768));
        panel.Arrange(new(0, 0, 1024, 768));
        input.SetFocusVisible(false);
        input.SetFocus(next == ArcadeControlScreen.Pause ? resume : null);
    }

    internal int? PauseFocus => exit.IsFocusVisible ? 1 : resume.IsFocusVisible ? 0 : null;
    internal void SetPaused(bool paused) => Show(paused ? ArcadeControlScreen.Pause : ArcadeControlScreen.Play);
    internal void MovePauseFocus(int delta) => input.HandleCommand(delta > 0 ? UiCommand.MoveRight : UiCommand.MoveLeft);
    internal void ActivatePauseFocus() => input.HandleCommand(UiCommand.Activate);

    internal bool Press(Vector2 point, ArcadeControlScreen next)
    {
        Cancel();
        Show(next);
        previous = point;
        tracking = Route(point, UiPointerPhase.Down);
        return tracking;
    }

    internal bool Move(Vector2 point)
    {
        if (tracking) Route(point, UiPointerPhase.Move);
        return tracking;
    }

    internal bool Tap(Vector2 point, ArcadeControlScreen now) => Press(point, now) && Release(point, now);

    internal bool Release(Vector2 point, ArcadeControlScreen now)
    {
        if (!tracking) return false;
        tracking = false;
        Route(point, screen == now ? UiPointerPhase.Up : UiPointerPhase.Cancel);
        return true;
    }

    internal void Cancel()
    {
        if (!tracking) return;
        tracking = false;
        Route(previous, UiPointerPhase.Cancel);
    }

    private bool Route(Vector2 position, UiPointerPhase phase)
    {
        var point = new UiPoint(position.X, position.Y);
        var prior = new UiPoint(previous.X, previous.Y);
        previous = position;
        return input.HandlePointer(new(UiPointerKind.Mouse, 0, point, prior, UiPointerButton.Primary, phase, 0, true));
    }
}
