using WindEngine.Input;
using WindEngine;

/// <summary>Script a controller on top of the normal Windows key, pointer and touch source.</summary>
internal sealed class ArcadeGamepadSource(IInputSource platform) : IInputSource
{
    // Window creation can enqueue an unrelated WM_MOUSEMOVE after a scripted pad press.
    internal bool ScriptedOnly { get; init; }
    internal InputGamePadType Type { get; set; } = InputGamePadType.Xbox;
    private InputGamePadState pad = new(71, InputGamePadButtons.None, default) { Type = InputGamePadType.Xbox };

    internal void Set(InputGamePadButtons buttons, InputPoint leftStick = default) =>
        pad = new InputGamePadState(71, buttons, leftStick) { Type = Type };

    public InputGamePadFrame GetGamePads() => new(pad);
    public System.Numerics.Vector3? GetGravity() => platform.GetGravity();
    public void DiscardPendingInput() => platform.DiscardPendingInput();
    public int? MaximumTouchCount => platform.MaximumTouchCount;
    public InputKeyboardState GetKeyboardState() => platform.GetKeyboardState();
    public InputMouseState GetMouseState() => platform.GetMouseState();
    public IReadOnlyList<InputTouch> GetTouchState() => platform.GetTouchState();
    public bool SupportsOrderedInput => ScriptedOnly || platform.SupportsOrderedInput;
    public bool TryDequeueInputEvent(out InputEvent inputEvent)
    {
        if (!ScriptedOnly) return platform.TryDequeueInputEvent(out inputEvent);
        inputEvent = default;
        return false;
    }
    public bool TryDequeueMouseState(out InputMouseState state) => platform.TryDequeueMouseState(out state);
}
