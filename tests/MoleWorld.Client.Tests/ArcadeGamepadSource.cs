using WindEngine;

/// <summary>Script a controller on top of the normal Windows key, pointer and touch source.</summary>
internal sealed class ArcadeGamepadSource(IInputSource platform) : IInputSource
{
    private InputGamePadState pad = new(71, InputGamePadButtons.None, default) { Type = InputGamePadType.Xbox };

    internal void Set(InputGamePadButtons buttons, InputPoint leftStick = default) =>
        pad = new InputGamePadState(71, buttons, leftStick) { Type = InputGamePadType.Xbox };

    public InputGamePadState GetGamePadState() => pad;
    public int? MaximumTouchCount => platform.MaximumTouchCount;
    public InputKeyboardState GetKeyboardState() => platform.GetKeyboardState();
    public InputMouseState GetMouseState() => platform.GetMouseState();
    public IReadOnlyList<InputTouch> GetTouchState() => platform.GetTouchState();
    public void SetTouchDisplaySize(int width, int height) => platform.SetTouchDisplaySize(width,height);
    public bool SupportsOrderedInput => platform.SupportsOrderedInput;
    public bool TryDequeueInputEvent(out InputEvent inputEvent) => platform.TryDequeueInputEvent(out inputEvent);
    public bool TryDequeueMouseState(out InputMouseState state) => platform.TryDequeueMouseState(out state);
}
