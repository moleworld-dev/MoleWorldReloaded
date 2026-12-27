namespace MoleWorld.Simulation;

public sealed partial class FarmGame
{
    public const int FishId = 14172, BirdsId = 14182;
    public static bool IsWildlife(int id) => id is FishId or BirdsId;

    public bool BuyWildlife(int id)
    {
        if (!IsWildlife(id)) return false;
        var item = Item(id);
        if (produce.ContainsKey(id)) { Status = $"已经拥有{item.Name}"; return false; }
        if (gifts.TryGetValue(id, out int count))
        {
            if (count == 1) gifts.Remove(id);
            else gifts[id] = count - 1;
        }
        else if (!Pay(item)) return false;
        // VillageMenuLayer.addNewObject2Map:gift: (0x64de4) only sets an invisible
        // map flag for fish and birds. Neither enters the pet or construction XP path.
        produce.Add(id, 1);
        Revision++;
        Status = $"{item.Name}已来到庄园";
        return true;
    }

    // Earlier saves treated the zero-size effects as permanent one-cell decorations.
    private void RestoreWildlife()
    {
        if (IsWildlife(SelectedConstructionId)) { SelectedConstructionId = LandId; Revision++; }
        foreach (var (site, id) in structureKinds.Where(pair => IsWildlife(pair.Value)).ToArray())
        {
            ReleaseSite(site, Item(id));
            produce[id] = 1;
            Revision++;
        }
    }
}
