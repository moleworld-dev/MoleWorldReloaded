using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal int SpringCurtainFrame(Tile site) => crowd.SpringCurtainFrame(site);
    internal IEnumerable<(Tile Site, int? Action, Vector2 Position)> ResidentRestActivity => crowd.RestActivity;
    internal (int Id, Tile? BornAt, Vector2 Position)[] IdleResidentActors => crowd.IdleResidentActors;
    internal IEnumerable<(int Id, int Edge, Tile From, Tile[] Path)> ResidentWanderRoutes => crowd.ResidentWanderRoutes;
}
