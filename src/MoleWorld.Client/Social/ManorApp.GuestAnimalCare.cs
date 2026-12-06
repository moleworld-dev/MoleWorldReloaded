using Vector2 = System.Numerics.Vector2;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal IReadOnlyList<(int Instance, int ObjectId, Vector2 Point)> GuestAnimalCareFlags => visits.AnimalCareFlags;
    internal IReadOnlyList<(int Instance, int ObjectId, Vector2 World)> GuestAnimalCareTargets => visits.AnimalCareTargets;
    internal bool IsWashingGuestAnimal => page == Page.Visits && visits.WashingAnimal;
}
