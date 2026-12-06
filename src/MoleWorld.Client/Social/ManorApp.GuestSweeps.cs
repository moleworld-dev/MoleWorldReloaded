using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal IReadOnlyList<(int Room, Vector2 Point)> GuestSweepFlags => visits.VisibleSweepFlags;
    internal IReadOnlyList<(int Room, Vector2 World)> GuestSweepTargets => visits.SweepTargets;
    internal Vector2 GuestVisitCamera => visits.GuestCamera;
    internal bool IsSweepingGuestHouse => page == Page.Visits && visits.Sweeping;
}
