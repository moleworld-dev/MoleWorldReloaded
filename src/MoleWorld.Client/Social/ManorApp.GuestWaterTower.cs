using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal Vector2? GuestWaterTowerPoint => page == Page.Visits ? visits.WaterTowerPoint : null;
    internal bool IsWateringGuestTower => page == Page.Visits && visits.Watering;
}
