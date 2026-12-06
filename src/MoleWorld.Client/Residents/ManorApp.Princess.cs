using MoleWorld.Client.Residents;
using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal Vector2? PrincessScreenPosition => crowd.PrincessPosition - camera;
    internal Vector2? PrincessTouchPosition => crowd.PrincessHitCenter - camera;
    internal Vector2? PrincessPromptPosition => crowd.PrincessPromptWorld - camera;
    internal Vector2? PetScreenPosition(int key) => crowd.PetPosition(key) - camera;

    private void GreetPrincess()
    {
        int reward = crowd.GreetPrincess(Game, scene.TileWidth, CurrentTime);
        if (reward == 0) manorNotice = ResidentMessageBox.Notice(Game.Status);
        // Sound 213 (NPC_009H) is registered, but has no clip in this IPA.
        if (reward == -1)
        {
            if (Random.Shared.Next(4) != 3) PlayFarmSound(Random.Shared.Next(182, 185));
            if (crowd.PrincessOffersQuest)
            {
                OpenTasks();
                questBook!.OpenEvents(club: true);
            }
        }
        if (reward <= 0) return;
        PlayFarmSound(99);
        PlayFarmSound(30);
        SaveProgress();
    }
}
