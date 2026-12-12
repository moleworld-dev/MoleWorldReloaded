using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using System.Text.Json;
using MoleWorld.Client.Regions;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client.Social;

internal sealed partial class ManorVisitsView
{
    private GoldenIslandGuestView? guestIsland;
    private bool flightOffered, cancelFlight;
    private string? departureText;
    private static readonly Rect GuestYes = new(386,438,122,52), GuestNo = new(551,438,122,52);
    internal bool GuestIslandOpen => guestIsland != null;
    internal bool WateringGuestTree => guestIsland?.Watering == true;
    internal Vector2? GuestTreePoint => guestIsland?.FlagPoint;
    internal Vector2? GuestFlightPoint => page == Page.Estate && guestIsland == null ? new Vector2(100,435)-camera : null;

    private void OfferGuestFlight()
    {
        // Scene 1 reads the visited owner's level. Both Silt profiles exceed 17.
        // Lele has no published island profile and hosts an unlocked offline example.
        flightOffered = true;
        cancelFlight = false;
        playSound(32);
    }

    private void DrawGuestFlight(DrawingContext g,ManorHud hud,ManorContent content)
    {
        if (departureText == null)
        {
            using var document = JsonDocument.Parse(content.Data("TravelMessages"));
            departureText = document.RootElement[1].GetString()!;
        }
        ManorHud.ShadeViewport(g, new Color(0, 0, 0, 115));
        g.DrawImage(content.Picture("TravelMessage"),309,240);
        hud.Wrap(g,departureText,new(379,285,286,110),20,new Color(255,255,204));
        g.DrawImage(content.Picture("TravelConfirm"),GuestYes.X,GuestYes.Y);
        g.DrawImage(content.Picture("TravelCancel"),GuestNo.X,GuestNo.Y);
        if (cancelFlight) { g.SetColor(ManorHud.Cream); g.DrawRect(GuestNo.X-2,GuestNo.Y-2,GuestNo.Width+4,GuestNo.Height+4); }
    }

    private void GuestFlightTap(Vector2 point)
    {
        if (ManorHud.Inside(GuestNo,point)) flightOffered = false;
        else if (ManorHud.Inside(GuestYes,point))
        {
            guestIsland = openGuestIsland(GuestKey);
            guestIsland?.SetViewport(Viewport, controlsViewport);
            flightOffered = false;
        }
    }

    private void GuestFlightKey(KeyCode key)
    {
        if (key is KeyCode.Back or KeyCode.Escape) flightOffered = false;
        else if (key is KeyCode.Right or KeyCode.Left or KeyCode.Tab) cancelFlight = !cancelFlight;
        else if (key is KeyCode.Return or KeyCode.Space) GuestFlightTap(cancelFlight ? new(610,464) : new(446,464));
    }
}
