using WindEngine.Input;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal bool FriendsWideSession { get; init; }

    private IEnumerable<bool> VerifyFriendsWide()
    {
        Tap(new(81, 710));
        yield return true;
        Require(!InManor && PresentedFrameImage.Width == Width, "The friend roster opens in the original viewport.");
        Loop.Post(() => ResizeHudWindow!(1150, 600));
        for (int i = 0; i < 90 && Viewport.Transform.OffsetX == 0; i++) yield return true;
        yield return true;
        int left = Viewport.EnclosingLogicalBounds.X;
        int right = Viewport.EnclosingLogicalBounds.X + Viewport.EnclosingLogicalBounds.Width;
        Require(left < -100 && right > Width + 100 && PresentedFrameImage.Width == right - left,
            "The friend pages extend to the actual window edges.");

        void CheckWings(string name)
        {
            var screen = Capture(name, presented: true);
            int stride = PresentedFrameImage.Width;
            int opaque = 0;
            for (int y = 220; y < 650; y += 5)
            {
                if ((screen[y * stride + 15] & 0xffffff) != 0) opaque++;
                if ((screen[y * stride + stride - 16] & 0xffffff) != 0) opaque++;
            }
            Require(opaque >= 170, "The scene fills both wings outside the original design bounds.");
        }

        CheckWings("friends-wide-roster");
        Tap(new(right - 160, 52));
        Require(UI.Services.TextInput is { Enabled: true }, "The relocated search opens native input in the right wing.");
        ReplaceName("8095066");
        Tap(new(right - 40, 52));
        Require(UI.Services.TextInput is { Enabled: false }, "The relocated search button submits the nickname field.");
        Tap(new(341, 148));
        yield return true;
        Require(GuestIslandFlightPoint.HasValue, "The search result enters Silt's real winter estate.");
        CheckWings("friends-wide-winter");
        Key((KeyCode)'T');
        var plane = GuestIslandFlightPoint!.Value;
        Require(GuestVisitCamera.X == -left && plane.X < 0, "The west coast and its seaplane extend into the left wing.");
        VipTouch(new(left + 50, 70), new(left + 4, 70));
        Require(GuestIslandFlightPoint == plane, "Dragging from the owner HUD leaves the estate camera in place.");
        int xp = Game.Experience;
        Tap(plane);
        yield return true;
        Capture("friends-wide-flight-confirm", presented: true);
        VipTouch(new(left + 120, 430), new(445, 464));
        Require(!InGuestIsland && GuestIslandFlightPoint == plane, "Starting a drag beside the modal cannot confirm a flight.");
        Tap(new(445, 464));
        yield return true;
        Require(InGuestIsland && GuestShellTreeFlag.HasValue, "The centered button opens the friend's real island.");
        CheckWings("friends-wide-golden-island");
        VipTouch(new(left + 50, 70), GuestShellTreeFlag);
        Require(InGuestIsland && !WateringGuestShellTree && Game.Experience == xp,
            "Dragging from the visitor HUD cannot water the friend's tree.");
        Tap(new(left + 78, 713));
        Require(!InGuestIsland && GuestIslandFlightPoint == plane, "The left-edge guest return preserves the departure coast.");
        Tap(new(left + 78, 713));
        Require(Game.HasVisitedNpcManor, "The left-edge estate return commits the visit.");
        Tap(new(left + 70, 713));
        Tap(new(left + 70, 713));
        Require(InManor, "The roster returns to the home manor through its left-edge control.");
        Console.WriteLine("Friends wide: roster search, winter coast and seaplane, centered flight and Golden Island, drag boundaries, and left-corner return passed.");
    }
}
