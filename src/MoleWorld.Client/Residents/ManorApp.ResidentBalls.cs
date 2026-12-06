using MoleWorld.Client.Residents;
using MoleWorld.Simulation;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    private ScreenWipe? ballWipe;
    private FarmGame? ballWipeGame;
    private double ballWipeStarted;
    private bool ballMouse;
    private int? ballFinger;
    internal bool BallWipeVisible => ballWipe != null;

    private void ShowBallImpact(int id, Vector2 world)
    {
        if (estate != Estate.Home || !VillageHudInteractive || farmAudioSuspended) return;
        var view = ScreenViewport;
        bool snowball = id == FarmGame.SnowballId;
        var pattern = content.Picture(snowball ? "Scenery_snow_ball_effect" : "Scenery_water_ball_effect");
        float scale = snowball ? 2.5f : 1.5f;
        Vector2 center = world - camera;
        if (!ManorHud.Inside(view, center)) center = new(view.X + view.Width * .5f, view.Y + view.Height * .5f);
        static float Adjust(float coordinate, float min, float max, float halfSize) =>
            coordinate > max - halfSize / 2 ? coordinate - halfSize :
            coordinate < min + halfSize / 2 ? coordinate + halfSize : coordinate;
        center = new(Adjust(center.X, view.X, view.X + view.Width, pattern.Width * scale / 2),
            Adjust(center.Y, view.Y, view.Y + view.Height, pattern.Height * scale / 2));
        ballWipe = new(Render.GraphicsDriver, pattern, content.Picture("Scenery_ball_eraser"), scale, center);
        ballWipeGame = Game;
        ballWipeStarted = animationTime;
        // A drag started on the map belongs to that gesture through release.
        // Cancel its map action and swallow its remaining events.
        bool heldMouse = mouseDown;
        int? heldFinger = finger;
        ResetInput();
        ballMouse = heldMouse && heldFinger == null;
        ballFinger = heldFinger;
    }

    private void CloseBallWipe()
    {
        ballWipe?.Dispose();
        ballWipe = null;
        ballWipeGame = null;
    }

    private bool HandleBallWipeInput(InputEvent e)
    {
        if (ballWipe == null && !ballMouse && ballFinger == null) return false;
        Vector2 Logical(InputPoint point) => new(Render.ScreenScales.InvMapTouchX(point.X), Render.ScreenScales.InvMapTouchY(point.Y));
        switch (e.Kind)
        {
            case InputEventKind.Mouse when ballFinger == null:
                var m = e.MouseState;
                var mouse = Logical(m.Position);
                bool down = m.LeftButton == InputButtonState.Pressed;
                if (down && !ballMouse) ballWipe?.Press(mouse);
                else if (down) ballWipe?.Move(mouse);
                else if (ballMouse) ballWipe?.Release(mouse);
                ballMouse = down;
                lastWheel = m.ScrollWheelValue;
                break;
            case InputEventKind.Touch when !ballMouse:
                var t = e.TouchState;
                var touch = Logical(t.Position);
                if (t.State == InputTouchState.Pressed && ballFinger == null)
                {
                    ballFinger = t.Id;
                    ballWipe?.Press(touch);
                }
                else if (ballFinger == t.Id)
                {
                    if (t.State == InputTouchState.Moved) ballWipe?.Move(touch);
                    if (t.State == InputTouchState.Released) ballWipe?.Release(touch);
                    if (t.State == InputTouchState.Invalid) ballWipe?.Cancel();
                    if (t.State is InputTouchState.Released or InputTouchState.Invalid) ballFinger = null;
                }
                break;
            case InputEventKind.Keyboard:
                keys = e.KeyboardState;
                break;
            case InputEventKind.CancelMouse when ballMouse:
                ballMouse = false;
                ballWipe?.Cancel();
                break;
            case InputEventKind.Reset:
                ResetInput();
                break;
        }
        return true;
    }
}
