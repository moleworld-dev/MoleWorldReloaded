using WindEngine.UI.Core;
using WindEngine.UI.Input;
using WindEngine.UI.Scrolling;

namespace MoleWorld.Client;

// The retail item grids glide after a drag but never bounce beyond the ends of the shelf.
internal sealed class StoreShelf : UiScrollViewNode
{
    private const double ReleaseWindow = .1; // WindEngine's drag velocity sample window, in seconds.
    private double lastMove = double.NegativeInfinity;
    private bool gliding;

    internal StoreShelf(float wheelAmount)
    {
        InertiaEnabled = true;
        BounceEnabled = false;
        WheelScrollAmount = wheelAmount;
    }

    // Both shops own their input roots. Advance scroll physics once per fixed update, independent of drawing.
    internal void Advance(UiRoot root)
    {
        if (!gliding) return;
        float before = ScrollY;
        root.Update();
        if (Math.Abs(ScrollY - before) < .25f) StopMotion();
    }

    // A tap that arrests a glide must not also select an item or complete a double tap.
    internal bool StopMotion()
    {
        bool stopped = gliding;
        lastMove = double.NegativeInfinity;
        gliding = false;
        SetScrollOffset(ScrollX, ScrollY);
        return stopped;
    }

    protected override bool OnPointerEvent(UiInputRouter router, UiPointerEvent e)
    {
        // A wheel notch still moves by the original fixed amount, without a second impulse.
        if (e.Phase == UiPointerPhase.Wheel && e.WheelDelta != 0)
        {
            StopMotion();
            ScrollBy(0, -e.WheelSteps * WheelScrollAmount);
            return true;
        }

        if (e.Phase == UiPointerPhase.Down) StopMotion();
        float before = ScrollY;
        bool handled = base.OnPointerEvent(router, e);
        if (e.Phase == UiPointerPhase.Move && ScrollY != before) lastMove = e.TimestampSeconds;
        // Touch hosts need not send stationary samples. Discard stale velocity after a drag-and-hold.
        if (e.Phase == UiPointerPhase.Up && e.TimestampSeconds - lastMove is >= 0 and < ReleaseWindow)
            gliding = true;
        else if (e.Phase is UiPointerPhase.Up or UiPointerPhase.Cancel)
            StopMotion();
        return handled;
    }

    protected override void OnDescendantFocused(UiInputRouter router, UiNode node)
    {
        if (!router.FocusVisible) return;
        StopMotion();
        base.OnDescendantFocused(router, node);
    }
}
