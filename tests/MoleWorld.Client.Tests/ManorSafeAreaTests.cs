using WindEngine.Input;
using WindEngine.Display;
using MoleWorld.Client;
using MoleWorld.Client.WashRoom;
using WindEngine;

internal static class ManorSafeAreaTests
{
    internal static void Run()
    {
        Rect design = new(0, 0, 1024, 768), wide = new(-400, 0, 1824, 768);
        Rect wideSafe = new(-330, 0, 1664, 768);
        var unchanged = ManorViewport.Fit(wide, wideSafe);
        Check(unchanged.View == wide && unchanged.SafeArea == wideSafe && !unchanged.HasProjection,
            "Wide windows retain their scene viewport and use the inset rectangle for controls.");
        var title = new ManorTitle(null!) { Viewport = wide, SafeViewport = wideSafe };
        Check(title.PointerButtons().First().Bounds == wideSafe, "The title's full-page tap stops at the safe edge.");
        Check(WashRoomGame.ResultCloseBounds(wideSafe).X == 1255, "The washroom close button uses the safe right edge.");
        Check(WashRoomGame.ResultConfirmBounds(wideSafe).X == 1202, "The washroom confirm button uses the safe right edge.");

        var shifted = ManorViewport.Fit(new(-48, 0, 1120, 768), new(24, 0, 1048, 768));
        Check(shifted.SafeArea == new Rect(0, 0, 1048, 768) && shifted.ScaleX == 1 && shifted.OffsetX == 24,
            "An asymmetric safe area preserves the original scale when the design can be shifted.");

        var fitted = ManorViewport.Fit(design, new(64, 0, 832, 768));
        Check(fitted.SafeArea == design && fitted.ScaleX == .8125f && fitted.OffsetX == 64,
            "A narrower safe area fits the whole board and preserves its height.");
        Check(fitted.View.X * fitted.ScaleX + fitted.OffsetX <= 0 &&
            (fitted.View.X + fitted.View.Width) * fitted.ScaleX + fitted.OffsetX >= design.Width,
            "The scene remains wide enough to cover the native window.");

        var screen = Viewport.Create(2048, 1536, 1024, 768);
        InputPoint actual = new(154, 200), previous = new(128, 192);
        var touch = new InputTouch(7, actual, previous, true, InputTouchState.Moved);
        var mouse = new InputMouseState(actual, InputButtonState.Pressed, InputButtonState.Released, 120);
        var original = InputEvent.Touch(touch) with { EnqueueTimestamp = 710 };
        var pointer = original.Project(screen, fitted.PointerTransform);
        Check(pointer.TouchState == touch && pointer.EnqueueTimestamp == original.EnqueueTimestamp,
            "Projection preserves raw device coordinates and original enqueue time.");
        Check(pointer.LogicalPosition == new System.Numerics.Vector2(16, 100) &&
            pointer.PreviousLogicalPosition == new System.Numerics.Vector2(0, 96),
            "Both touch positions use the same inverse after drawable scaling.");
        var click = InputEvent.Mouse(mouse).Project(screen, fitted.PointerTransform);
        Check(click.MouseState == mouse && click.LogicalPosition == pointer.LogicalPosition,
            "Mouse edges preserve buttons and wheel and use the same board projection.");
        var keyboard = InputEvent.Keyboard(InputKeyboardState.Empty);
        Check(keyboard.Project(screen, fitted.PointerTransform) == keyboard, "Keyboard events remain intact.");
        Check(InputEvent.Mouse(mouse).Project(screen, unchanged.PointerTransform).LogicalPosition ==
            original.Project(screen).LogicalPosition, "Clearing the projection restores the underlying input.");
        Console.WriteLine("PASS Manor safe-area viewports, washroom anchors, and pointer projection and event metadata.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
