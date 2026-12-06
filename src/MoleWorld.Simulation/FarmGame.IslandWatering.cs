namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    private int islandWateringExperienceCredited;
    public int IslandWateringExperienceCredited => islandWateringExperienceCredited;

    public void SyncIslandWateringExperience(int lifetimeAwarded)
    {
        if (lifetimeAwarded <= islandWateringExperienceCredited) return;
        int newlyAwarded = lifetimeAwarded - islandWateringExperienceCredited;
        Experience = AddReward(Experience, newlyAwarded);
        islandWateringExperienceCredited = lifetimeAwarded;
        Revision++;
    }
}
