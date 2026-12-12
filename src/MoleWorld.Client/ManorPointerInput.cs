using WindEngine.Display;
using WindEngine;

namespace MoleWorld.Client;

// Apply the inverse of the frame projection before both node hit testing and legacy input.
internal sealed class ManorPointerInput(IInputSource source) : IInputSource
{
    private readonly List<InputTouch> mappedTouches = [];
    private float scale = 1, offset;
    private bool IsIdentity => scale == 1 && offset == 0;

    internal void SetViewport(ManorViewport viewport, ViewportTransform screen)
    {
        scale = viewport.ScaleX;
        offset = (float)(viewport.OffsetX * screen.ScaleX + screen.OffsetX * (1 - scale));
    }

    private InputPoint Map(InputPoint point) => new((point.X - offset) / scale, point.Y);
    private InputMouseState Map(InputMouseState state) => state with { Position = Map(state.Position) };
    private InputTouch Map(InputTouch state) => state with
    {
        Position = Map(state.Position),
        PreviousPosition = Map(state.PreviousPosition)
    };

    public bool SupportsOrderedInput => source.SupportsOrderedInput;
    public bool TryDequeueInputEvent(out InputEvent input)
    {
        if (!source.TryDequeueInputEvent(out input)) return false;
        if (!IsIdentity)
            input = input.Kind switch
            {
                InputEventKind.Mouse => input with { MouseState = Map(input.MouseState) },
                InputEventKind.Touch => input with { TouchState = Map(input.TouchState) },
                _ => input
            };
        return true;
    }

    public InputMouseState GetMouseState()
    {
        var state = source.GetMouseState();
        return IsIdentity ? state : Map(state);
    }

    public bool TryDequeueMouseState(out InputMouseState state)
    {
        if (!source.TryDequeueMouseState(out state)) return false;
        if (!IsIdentity) state = Map(state);
        return true;
    }

    public IReadOnlyList<InputTouch> GetTouchState()
    {
        var touches = source.GetTouchState();
        if (IsIdentity) return touches;
        mappedTouches.Clear();
        foreach (var touch in touches) mappedTouches.Add(Map(touch));
        return mappedTouches;
    }

    public int? MaximumTouchCount => source.MaximumTouchCount;
    public InputKeyboardState GetKeyboardState() => source.GetKeyboardState();
    public InputGamePadState GetGamePadState() => source.GetGamePadState();
    public InputGamePadPair GetGamePadPair() => source.GetGamePadPair();
    public InputGamePadFrame GetGamePads() => source.GetGamePads();
    public bool SupportsGamepadVibration => source.SupportsGamepadVibration;
    public void SetGamepadVibration(int deviceId, TimeSpan duration) => source.SetGamepadVibration(deviceId, duration);
    public void SetTouchDisplaySize(int width, int height) => source.SetTouchDisplaySize(width, height);
}
