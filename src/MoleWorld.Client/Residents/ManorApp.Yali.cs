using MoleWorld.Simulation;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal Vector2? YaliScreenPosition => crowd.YaliHitCenter - camera;
    internal Vector2? YaliPromptScreenPosition => crowd.YaliPromptWorld - camera;
    internal Vector2? YaliScreenFoot => crowd.YaliFootWorld - camera;
    internal (Tile Site, int Item, int? Action, Vector2 Position)[] YaliFoodResidents => crowd.YaliFoodResidents;
    internal int BlowingParticleCount(Tile site) => crowd.BlowingParticleCount(site);
    internal float? ResidentCopterLift(Tile site) => crowd.ResidentCopterLift(site);

    private bool BeginYaliFoodPlacement()
    {
        if (Game.BeginYaliGift(CurrentTime) == null) return false;
        BeginEdit(true);
        return true;
    }

    private void OpenYaliAssignment()
    {
        OpenTasks();
        questBook!.OpenEvents(club: false, showAssignment: true);
    }
}
