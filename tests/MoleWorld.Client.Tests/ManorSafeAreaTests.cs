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

        var transform = Viewport.Create(2048, 1536, 1024, 768).Transform;
        var source = new PointerSource();
        var input = new ManorPointerInput(source);
        input.SetViewport(fitted, transform);
        InputPoint actual = new(154, 200), previous = new(128, 192);
        var touch = new InputTouch(7, actual, previous, true, InputTouchState.Moved);
        var mouse = new InputMouseState(actual, InputButtonState.Pressed, InputButtonState.Released, 120);
        source.Touch = touch;
        source.Mouse = mouse;
        var original = InputEvent.Touch(touch);
        source.Events.Enqueue(original);
        source.Events.Enqueue(InputEvent.Mouse(mouse));
        source.Events.Enqueue(InputEvent.Keyboard(InputKeyboardState.Empty));
        InputPoint board = new(32, 200), boardPrevious = new(0, 192);
        Check(input.TryDequeueInputEvent(out var pointer) && pointer.TouchState == touch with
            { Position = board, PreviousPosition = boardPrevious }, "Ordered touch and its previous position use the same inverse.");
        Check(pointer == original with { TouchState = pointer.TouchState },
            "Projection changes only touch positions and preserves the original enqueue time.");
        Check(input.TryDequeueInputEvent(out var click) && click.MouseState == mouse with { Position = board },
            "Ordered mouse edges are projected without changing buttons or wheel input.");
        Check(input.TryDequeueInputEvent(out var keyboard) && keyboard.KeyboardState == InputKeyboardState.Empty,
            "Keyboard events remain intact.");
        Check(input.GetTouchState()[0].Position == board && input.GetMouseState().Position == board &&
            input.TryDequeueMouseState(out var queuedMouse) && queuedMouse.Position == board,
            "Polling and queued mouse APIs use the same projection.");
        input.SetViewport(unchanged, transform);
        Check(input.GetMouseState() == mouse && input.GetTouchState()[0] == touch,
            "Clearing the projection restores the underlying input.");
        Console.WriteLine("PASS Manor safe-area viewports, washroom anchors, and ordered and polled pointer input.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private sealed class PointerSource : IInputSource
    {
        public Queue<InputEvent> Events { get; } = new();
        public InputTouch Touch;
        public InputMouseState Mouse;
        public bool SupportsOrderedInput => true;
        public int? MaximumTouchCount => 1;
        public bool TryDequeueInputEvent(out InputEvent inputEvent) => Events.TryDequeue(out inputEvent);
        public bool TryDequeueMouseState(out InputMouseState state) { state = Mouse; return true; }
        public InputMouseState GetMouseState() => Mouse;
        public IReadOnlyList<InputTouch> GetTouchState() => [Touch];
        public InputGamePadState GetGamePadState() => default;
        public InputKeyboardState GetKeyboardState() => InputKeyboardState.Empty;
        public void SetTouchDisplaySize(int width, int height) { }
    }
}
