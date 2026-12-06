using WindEngine;

internal sealed partial class ManorVerification
{
    private void EnterWithPrimaryTouch()
    {
        var scales = Render.ScreenScales;
        var button = new InputPoint(scales.TransX + 512 * scales.ScaleRatioX,
            scales.TransY + 686 * scales.ScaleRatioY);
        var cancelMouse = new InputEvent { Kind = InputEventKind.CancelMouse };
        void Touch(int id, InputTouchState state) =>
            Input.Dispatch(InputEvent.Touch(new(id, button, button, state != InputTouchState.Pressed, state)));

        Input.Dispatch(InputEvent.Mouse(new(button, InputButtonState.Pressed, InputButtonState.Released, 0)));
        Input.Dispatch(cancelMouse);
        Input.Dispatch(InputEvent.Mouse(new(button, InputButtonState.Released, InputButtonState.Released, 0)));
        Require(Game == null, "A cancelled mouse press activated the title button.");

        Touch(1, InputTouchState.Pressed);
        Touch(1, InputTouchState.Invalid);
        Touch(1, InputTouchState.Released);
        Require(Game == null, "A cancelled touch activated the title button.");
        Touch(2, InputTouchState.Pressed);
        Input.Dispatch(new InputEvent { Kind = InputEventKind.Reset });
        Touch(2, InputTouchState.Released);
        Require(Game == null, "A touch survived a full input reset.");

        // The Android host cancels mouse capture before dispatching every touchscreen event.
        Input.Dispatch(cancelMouse);
        Touch(3, InputTouchState.Pressed);
        Input.Dispatch(cancelMouse);
        Touch(4, InputTouchState.Pressed);
        Input.Dispatch(cancelMouse);
        Touch(4, InputTouchState.Released);
        Require(Game == null, "A secondary touch completed the primary touch gesture.");
        Input.Dispatch(cancelMouse);
        Touch(3, InputTouchState.Released);
        Require(Game != null, "Mouse capture cancellation interrupted the primary touchscreen gesture.");
    }
}
