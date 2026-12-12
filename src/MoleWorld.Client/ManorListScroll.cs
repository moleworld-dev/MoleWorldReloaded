using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using WindEngine;
using WindEngine.UI.Controls;
using WindEngine.UI.Geometry;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;
using WindEngine.UI.Scrolling;

namespace MoleWorld.Client;

internal readonly record struct ManorListButton(Rect Bounds, string Name, Action<Vector2> Activate);

// The content node keeps the original drawing and click coordinates while WindEngine moves and clips it.
internal sealed class ManorListScroll
{
    private readonly UiScrollViewNode scroll;
    private readonly ContentNode content;
    private readonly UiInputRouter input;
    private readonly UiOrientation orientation;
    private readonly Rect inputBounds;
    private float contentLength = -1;
    private int inputXOffset;
    private Vector2 previous;
    private Vector2 pressedAt;
    private bool activated;
    private bool hasButtons;
    private Action<Vector2>? queuedButton, background;

    internal Rect Viewport { get; }
    internal Rect InputBounds => new(inputBounds.X + inputXOffset, inputBounds.Y, inputBounds.Width, inputBounds.Height);
    internal float Offset => orientation == UiOrientation.Vertical ? scroll.ScrollY : scroll.ScrollX;
    internal Action? PointerScrolled { get; set; }

    internal ManorListScroll(Rect viewport, float wheelAmount = 60, Rect? inputBounds = null,
        UiOrientation orientation = UiOrientation.Vertical, float dragThreshold = 6)
    {
        Viewport = viewport;
        this.inputBounds = inputBounds ?? viewport;
        this.orientation = orientation;
        scroll = new()
        {
            InertiaEnabled = false,
            BounceEnabled = false,
            WheelScrollAmount = wheelAmount,
            DragScrollThreshold = dragThreshold,
            TouchDragScrollThreshold = dragThreshold,
        };
        content = new(viewport)
        {
            Focusable = false,
            HitTestMode = UiHitTestMode.SelfAndChildren,
            Activated = _ => { activated = !hasButtons; queuedButton = background; }
        };
        scroll.AddChild(content);
        input = new(scroll);
        SetContentLength(0);
    }

    internal void SetContentLength(float length)
    {
        if (contentLength == length) return;
        contentLength = length;
        content.Layout = UiLayoutSpec.Absolute(0, 0,
            orientation == UiOrientation.Horizontal ? Math.Max(length, Viewport.Width) : Viewport.Width,
            orientation == UiOrientation.Vertical ? Math.Max(length, Viewport.Height) : Viewport.Height);
        Arrange();
    }

    internal void SetButtons(IEnumerable<ManorListButton> buttons, Action<Vector2>? onBackground = null)
    {
        input.CancelAllPointers(UiPointerKind.Mouse);
        input.CancelAllPointers(UiPointerKind.Touch);
        hasButtons = true;
        background = onBackground;
        content.ClearChildren();
        foreach (var button in buttons)
        {
            Rect bounds = button.Bounds;
            content.AddChild(new ListButtonNode
            {
                Layout = UiLayoutSpec.Absolute(bounds.X - Viewport.X, bounds.Y - Viewport.Y, bounds.Width, bounds.Height),
                AccessibleName = button.Name,
                Focusable = false,
                Activated = _ => queuedButton = button.Activate
            });
        }
        Arrange();
    }

    internal void SetRows(int count, int rowHeight, Func<int, string> name, Action<int> activate, int firstRow = 0) =>
        SetButtons(Enumerable.Range(0, count).Select(i => new ManorListButton(
            new(Viewport.X, Viewport.Y + (firstRow + i) * rowHeight, Viewport.Width, rowHeight), name(i), _ => activate(i))));

    private void Arrange()
    {
        scroll.Measure(new(Viewport.Width, Viewport.Height));
        scroll.Arrange(new(Viewport.X, Viewport.Y, Viewport.Width, Viewport.Height));
    }

    internal void ScrollTo(float offset) => scroll.SetScrollOffset(
        orientation == UiOrientation.Horizontal ? offset : 0, orientation == UiOrientation.Vertical ? offset : 0);

    internal void ScrollToEnd() => ScrollTo(contentLength);

    // When an enclosing panel moves the drawing, route screen input back to the list's local coordinates.
    internal void SetInputXOffset(int offset)
    {
        if (inputXOffset == offset) return;
        input.CancelAllPointers(UiPointerKind.Mouse);
        input.CancelAllPointers(UiPointerKind.Touch);
        inputXOffset = offset;
    }

    internal void Reveal(float start, float end)
    {
        float viewportLength = orientation == UiOrientation.Vertical ? Viewport.Height : Viewport.Width;
        ScrollTo(Math.Clamp(Offset, Math.Min(start, end - viewportLength), start));
    }

    internal void Wheel(Vector2 point, int delta)
    {
        point.X -= inputXOffset;
        bool handled = orientation == UiOrientation.Vertical
            ? input.HandlePointer(new(UiPointerKind.Mouse, 0, Point(point), Point(point), UiPointerButton.None,
                UiPointerPhase.Wheel, delta, true))
            : scroll.ScrollWheel(delta, UiOrientation.Horizontal);
        if (handled) PointerScrolled?.Invoke();
    }

    internal bool Pointer(UiPointerPhase phase, Vector2 point, int? touchId)
    {
        point.X -= inputXOffset;
        float before = Offset;
        activated = false;
        queuedButton = null;
        if (phase == UiPointerPhase.Down) previous = pressedAt = point;
        input.HandlePointer(new(touchId.HasValue ? UiPointerKind.Touch : UiPointerKind.Mouse, touchId ?? 0,
            Point(point), Point(previous), UiPointerButton.Primary, phase, 0, true));
        previous = point;
        if (before != Offset) PointerScrolled?.Invoke();
        if (!ManorHud.Inside(inputBounds, point) || Vector2.DistanceSquared(pressedAt, point) > 100) return false;
        queuedButton?.Invoke(point);
        return activated;
    }

    internal void Draw(DrawingContext graphics, Action<DrawingContext> draw)
    {
        content.DrawContent = draw;
        try { scroll.DrawTree(graphics); }
        finally { content.DrawContent = null; }
    }

    private static UiPoint Point(Vector2 point) => new(point.X, point.Y);

    private sealed class ListButtonNode : UiButtonNode
    {
        protected override void DrawSelf(DrawingContext graphics) { }
    }

    private sealed class ContentNode(Rect viewport) : UiButtonNode
    {
        internal Action<DrawingContext>? DrawContent { get; set; }

        protected override void DrawSelf(DrawingContext graphics)
        {
            var bounds = GetAbsoluteBounds();
            graphics.PushState();
            try
            {
                graphics.Translate((int)MathF.Round(bounds.X - viewport.X), (int)MathF.Round(bounds.Y - viewport.Y));
                DrawContent?.Invoke(graphics);
            }
            finally { graphics.PopState(); }
        }
    }
}
