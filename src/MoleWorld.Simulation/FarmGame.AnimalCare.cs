namespace MoleWorld.Simulation;

// InstanceId identifies a visible map object or dog actor, including animals of the same species.
public readonly record struct CareAnimal(int InstanceId, int ObjectId);

public sealed partial class FarmGame
{
    // generateFindingAllAnimals: fills three slots in this order, preserving map order within a group.
    private static readonly (int ObjectId, int Experience)[] CareSpecies = [
        (14157, 200), (14164, 200), (14159, 100), (14137, 200), (14126, 100),
        (10006, 75), (10005, 50), (10004, 25), (10002, 25), (10003, 15), (10001, 15)
    ];
    private int lastAnimalCareDay = -1, animalVisitDay = -1;
    private byte caredFriendMask, animalVisitFriend;
    private readonly Dictionary<int,int> animalVisitAwards = [];

    public IReadOnlyList<CareAnimal> BeginFriendAnimalCare(string owner, IReadOnlyList<CareAnimal> animals, DateTimeOffset now)
    {
        EndFriendAnimalCare();
        byte friend = NeighborBit(owner);
        int day = LocalDayNumber(Math.Max(lastTime, now.ToUnixTimeMilliseconds()));
        if ((neighborFriends & friend) == 0 || (day == lastAnimalCareDay && (caredFriendMask & friend) != 0)) return [];
        animalVisitFriend = friend;
        animalVisitDay = day;
        var flags = new List<CareAnimal>(3);
        foreach (var species in CareSpecies)
        {
            foreach (var animal in animals)
            {
                if (animal.ObjectId != species.ObjectId || !animalVisitAwards.TryAdd(animal.InstanceId, species.Experience)) continue;
                flags.Add(animal);
                if (flags.Count == 3) return flags;
            }
        }
        return flags;
    }

    public int CareFriendAnimal(string owner, int instanceId, DateTimeOffset now, Random? random = null)
    {
        if (animalVisitFriend == 0 || animalVisitFriend != NeighborBit(owner) ||
            animalVisitDay != LocalDayNumber(Math.Max(lastTime, now.ToUnixTimeMilliseconds())) ||
            !animalVisitAwards.Remove(instanceId, out int xp)) return 0;

        Observe(now);
        if (lastAnimalCareDay != animalVisitDay) caredFriendMask = 0;
        lastAnimalCareDay = animalVisitDay;
        caredFriendMask |= animalVisitFriend;
        // The native soap flag grants its fixed XP at touch, before the bath animation.
        Experience = AddReward(Experience, xp);
        TryEarnMugwort(random);
        Revision++;
        return xp;
    }

    public void EndFriendAnimalCare()
    {
        animalVisitAwards.Clear();
        animalVisitFriend = 0;
        animalVisitDay = -1;
    }
}
