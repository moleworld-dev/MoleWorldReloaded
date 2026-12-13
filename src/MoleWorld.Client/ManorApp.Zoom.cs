using WindEngine;
using WindEngine.Graphics.Drawing;
using WindEngine.Graphics.Imaging;
using WindEngine.Input;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private static readonly Vector2 ZoomCenter = new(Width / 2, Height / 2);
    internal float ManorZoom { get; private set; } = 1;
    private DeviceImage? zoomFrame;
    private DrawingContext? zoomCanvas;
    private int? secondFinger;
    private Vector2 primaryPoint, secondaryPoint;

    // Keep the camera in unscaled map coordinates. HUD and dialogs stay in screen coordinates.
    private Vector2 ScreenToMap(Vector2 p) => ZoomCenter + (p - ZoomCenter) / ManorZoom;
    internal Vector2 MapToScreen(Vector2 p) => ZoomCenter + (p - ZoomCenter) * ManorZoom;
    private Rect WorldViewport
    {
        get
        {
            var view = MapViewport;
            if (ManorZoom == 1) return view;
            Vector2 start = ScreenToMap(new(view.X, view.Y));
            Vector2 end = ScreenToMap(new(view.X + view.Width, view.Y + view.Height));
            int x = (int)MathF.Round(start.X), y = (int)MathF.Round(start.Y);
            return new(x, y, (int)MathF.Round(end.X) - x, (int)MathF.Round(end.Y) - y);
        }
    }

    private bool CanZoomManor => InManor && Game.SouthExpanded && !stockOpen && !StoringEditObjects &&
        editDialog == EditDialog.None && manorNotice == null && upgradeDialog == null && ballWipe == null;

    private void ZoomManor(Vector2 oldCenter, Vector2 newCenter, float factor)
    {
        var anchor = camera + ScreenToMap(oldCenter);
        Rect bounds = ManorWorldBounds();
        float minimum = Math.Min(1, Math.Max((float)MapViewport.Width / bounds.Width, (float)MapViewport.Height / bounds.Height));
        ManorZoom = Math.Clamp(ManorZoom * factor, minimum, 1.6f);
        if (Math.Abs(ManorZoom - 1) < .001f) ManorZoom = 1;
        camera = ClampCamera(anchor - ScreenToMap(newCenter));
    }

    private bool HandlePinch(InputTouch touch, Vector2 point)
    {
        if (secondFinger == null)
        {
            if (finger == null || finger == touch.Id)
            {
                primaryPoint = point;
                return false;
            }
            if (touch.State != InputTouchState.Pressed || !CanZoomManor || manorHudPress || pointerList != null ||
                !ManorHud.Inside(MapViewport, point) || !ManorHud.Inside(MapViewport, primaryPoint)) return false;
            secondFinger = touch.Id;
            secondaryPoint = point;
            pressedEditTool = null;
            dragSource = pressedCropFlag = null;
            drag = false;
            return true;
        }
        if (touch.Id != finger && touch.Id != secondFinger) return true;
        if (touch.State == InputTouchState.Released || !CanZoomManor)
        {
            // Neither half of a pinch should become a tap on release.
            secondFinger = finger = null;
            return true;
        }
        var center = (primaryPoint + secondaryPoint) / 2;
        float distance = Vector2.Distance(primaryPoint, secondaryPoint);
        if (touch.Id == finger) primaryPoint = point;
        else secondaryPoint = point;
        float next = Vector2.Distance(primaryPoint, secondaryPoint);
        if (distance >= 8 && next >= 8) ZoomManor(center, (primaryPoint + secondaryPoint) / 2, next / distance);
        return true;
    }

    private DrawingContext BeginZoomFrame(Rect view)
    {
        if (zoomFrame == null || zoomFrame.Width < view.Width || zoomFrame.Height < view.Height)
        {
            zoomFrame?.Dispose();
            zoomFrame = Render.GraphicsDriver.CreateRenderTarget((view.Width + 127) & ~127, (view.Height + 127) & ~127);
            zoomCanvas = Render.CreateGraphics(zoomFrame);
        }
        zoomCanvas!.PushState();
        zoomCanvas.Translate(-view.X, -view.Y);
        zoomCanvas.ClipRect(view);
        return zoomCanvas;
    }
}
