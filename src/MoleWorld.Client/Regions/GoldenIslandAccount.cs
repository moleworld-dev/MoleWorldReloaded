using System.Text.Json.Serialization;
using MoleWorld.Simulation;

namespace MoleWorld.Client.Regions;

internal sealed partial class IslandSave
{
    internal FarmGame? Account { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SharedAccount { get; set; }

    // Old island saves and standalone simulations have a local wallet. Player saves read
    // the live manor account and omit all four legacy amounts when writing island progress.
    [JsonIgnore] public int Coins { get => Account?.Coins ?? field; set; } = 1600;
    [JsonIgnore] public int Potatoes { get => Account?.BonusCurrency ?? field; set; }
    [JsonIgnore] public int Experience { get => Account?.Experience ?? field; set; }
    [JsonIgnore] public int ManorExperience { get; set; }

    [JsonPropertyName("Coins"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyCoins { get => SharedAccount ? null : Coins; set => Coins = value ?? 1600; }
    [JsonPropertyName("Potatoes"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyShells { get => SharedAccount ? null : Potatoes; set => Potatoes = value ?? 0; }
    [JsonPropertyName("Experience"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyExperience { get => SharedAccount ? null : Experience; set => Experience = value ?? 0; }
    [JsonPropertyName("ManorExperience"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyManorExperience { get => SharedAccount ? null : ManorExperience; set => ManorExperience = value ?? 0; }
}

internal sealed partial class GoldenIslandGame
{
    internal int ClaimFreeShells(int count)
    {
        if (visitorEstate != null || count <= 0) return 0;
        if (State.Account is {} account) return account.ClaimFreeShells(count);
        int before = State.Potatoes;
        ChangeBalance(shells: count);
        return State.Potatoes - before;
    }

    private bool CreditRewardCurrency(int id, int count)
    {
        if (count <= 0 || visitorEstate != null) return false;
        switch (id)
        {
            case 701: ChangeBalance(coins: count); break;
            case 702: ChangeBalance(experience: count); break;
            case 703: State.Popularity = AddSaturated(State.Popularity, count); break;
            case 704: ChangeBalance(shells: count); break;
            default: return false;
        }
        return true;
    }

    private void ChangeBalance(int coins = 0, int shells = 0, int experience = 0)
    {
        if (State.Account is {} account)
        {
            account.ApplyIslandAccountChange(coins, shells, experience);
            return;
        }
        State.Coins = AddSaturated(State.Coins, coins);
        State.Potatoes = AddSaturated(State.Potatoes, shells);
        State.Experience = AddSaturated(State.Experience, experience);
    }
}
