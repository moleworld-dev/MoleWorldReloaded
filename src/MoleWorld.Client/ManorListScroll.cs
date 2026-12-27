using System.Diagnostics;
using WindEngine.Graphics.Drawing;
using Vector2 = System.Numerics.Vector2;
using WindEngine;
using WindEngine.UI.Collections;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;
using WindEngine.UI.Scrolling;

namespace MoleWorld.Client;

internal readonly record struct ManorListButton(Rect Bounds, string Name, Action<Vector2> Activate);

// Art keeps the game's source rectangles. WindEngine owns the scroll position, gestures and row pool.
internal sealed class ManorListScroll
{
    private readonly UiScrollViewNode scroll;
    private readonly ContentNode? content;
    private int pendingRow = -1;
    private Action<int>? activateRow;
    private readonly UiInputRouter input;
    private readonly UiRoot? shelfRoot;
    private readonly StoreShelf? shelf;
    private bool stopTap;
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

    internal static ManorListScroll Rows(Rect viewport) => new(viewport, virtualRows: true);

    internal ManorListScroll(Rect viewport, float wheelAmount = 60, Rect? inputBounds = null,
        UiOrientation orientation = UiOrientation.Vertical, float dragThreshold = 6, bool virtualRows = false,
        StoreShelf? shelf = null)
    {
        Viewport = viewport;
        this.inputBounds = inputBounds ?? viewport;
        this.orientation = orientation;
        if (virtualRows)
        {
            var list = new UiVirtualListNode();
            list.ItemActivated += (_, index) => pendingRow = index;
            scroll = list;
        }
        else
        {
            content = new(viewport)
            {
                Focusable = false,
                HitTestMode = UiHitTestMode.SelfAndChildren,
                Activated = _ => { activated = !hasButtons; queuedButton = background; }
            };
            scroll = shelf ?? new UiScrollViewNode();
            scroll.AddChild(content);
        }
        if (shelf != null)
        {
            this.shelf = shelf;
            shelfRoot = new UiRoot(scroll) { AutoUpdateViewportFromScreen = false };
        }
        else
        {
            scroll.InertiaEnabled = scroll.BounceEnabled = false;
            scroll.WheelScrollAmount = wheelAmount;
        }
        scroll.DragScrollThreshold = scroll.TouchDragScrollThreshold = dragThreshold;

        input = shelfRoot?.InputRouter ?? new(scroll);
        if (content != null) SetContentLength(0);
    }

    internal void SetContentLength(float length)
    {
        if (content == null) throw new InvalidOperationException("The row count determines the length of a virtual list.");
        if (contentLength == length) return;
        contentLength = length;
        content.Layout = UiLayoutSpec.Absolute(0, 0,
            orientation == UiOrientation.Horizontal ? Math.Max(length, Viewport.Width) : Viewport.Width,
            orientation == UiOrientation.Vertical ? Math.Max(length, Viewport.Height) : Viewport.Height);
        Arrange();
    }

    internal void SetButtons(IEnumerable<ManorListButton> buttons, Action<Vector2>? onBackground = null)
    {
        if (content == null) throw new InvalidOperationException("Use SetRows for a virtual list.");
        CancelPress();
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

    internal void SetRows(int count, int rowHeight, Func<int, string> name, Action<int> activate, int firstRow = 0)
    {
        var list = (UiVirtualListNode)scroll;
        CancelPress();
        activateRow = index =>
        {
            if (index >= firstRow) activate(index - firstRow);
        };
        contentLength = (firstRow + count) * rowHeight;
        list.SelectIndex(-1);
        list.ItemHeight = rowHeight;
        list.SetItems(firstRow + count, (button, index) =>
        {
            // The recipe book has a non-interactive header at the top of its scrolling content.
            button.HitTestMode = index < firstRow ? UiHitTestMode.None : UiHitTestMode.Self;
            button.AccessibleName = index < firstRow ? "" : name(index - firstRow);
        });
        Arrange();
    }

    private void CancelPress()
    {
        input.CancelAllPointers(UiPointerKind.Mouse);
        input.CancelAllPointers(UiPointerKind.Touch);
        pendingRow = -1;
        queuedButton = null;
    }

    private void Arrange()
    {
        if (shelfRoot != null)
        {
            shelfRoot.UpdateViewport(Viewport.X, Viewport.Y, Viewport.Width, Viewport.Height);
            return;
        }
        scroll.Measure(new(Viewport.Width, Viewport.Height));
        scroll.Arrange(new(Viewport.X, Viewport.Y, Viewport.Width, Viewport.Height));
    }

    internal void UpdateShelf(bool active)
    {
        if (shelfRoot == null || shelf == null) return;
        if (active) shelf.Advance(shelfRoot);
        else shelf.StopMotion();
    }

    internal void ScrollTo(float offset)
    {
        shelf?.StopMotion();
        scroll.SetScrollOffset(orientation == UiOrientation.Horizontal ? offset : 0,
            orientation == UiOrientation.Vertical ? offset : 0);
    }

    internal void ScrollToEnd() => ScrollTo(contentLength);

    // When an enclosing panel moves the drawing, route screen input back to the list's local coordinates.
    internal void SetInputXOffset(int offset)
    {
        if (inputXOffset == offset) return;
        CancelPress();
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
        pendingRow = -1;
        if (phase == UiPointerPhase.Down)
        {
            previous = pressedAt = point;
            stopTap = shelf?.StopMotion() == true;
        }
        input.HandlePointer(new(touchId.HasValue ? UiPointerKind.Touch : UiPointerKind.Mouse, touchId ?? 0,
            Point(point), Point(previous), UiPointerButton.Primary, phase, 0, true)
        {
            TimestampSeconds = shelf == null ? 0 : Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency
        });
        previous = point;
        // Activation auto-reveals a partially visible row. Taps must preserve the saved pixel offset.
        if (pendingRow >= 0 && before != Offset) ScrollTo(before);
        if (before != Offset) PointerScrolled?.Invoke();
        if (stopTap || !ManorHud.Inside(inputBounds, point) || Vector2.DistanceSquared(pressedAt, point) > 100) return false;
        if (pendingRow >= 0) activateRow?.Invoke(pendingRow);
        else queuedButton?.Invoke(point);
        return activated;
    }

    internal void Draw(DrawingContext graphics, Action<DrawingContext> draw)
    {
        if (content == null)
        {
            // Draw the original cards once, without the engine's default menu button skin or selection stripe.
            graphics.PushState();
            try
            {
                graphics.ClipRect(Viewport);
                graphics.Translate(0, -(int)MathF.Round(scroll.ScrollY));
                draw(graphics);
            }
            finally { graphics.PopState(); }
            return;
        }
        content.DrawContent = draw;
        try
        {
            if (shelfRoot != null) shelfRoot.Draw(graphics);
            else scroll.DrawTree(graphics);
        }
        finally { content.DrawContent = null; }
    }

    private UiPoint Point(Vector2 point) => shelfRoot == null ? new(point.X, point.Y)
        : new(point.X - Viewport.X, point.Y - Viewport.Y);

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
