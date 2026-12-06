using System.Buffers.Binary;
using System.Text.Json;
using MoleWorld.Client;
using MoleWorld.Client.Regions;
using MoleWorld.Simulation;

internal sealed partial class ManorVerification
{
    private const string IslandFixtureEstate = "manor/home.bin";
    private FarmMap? islandFixtureHomeMap;

    private FarmGame ReadIslandEstate()
    {
        if (islandFixtureHomeMap == null)
        {
            using var art = new ManorContent(Resources);
            islandFixtureHomeMap = ManorScene.Load(art.Data("Manor_home")).Map;
        }
        var bytes = Storage!.UserData.Read(IslandFixtureEstate) ?? throw new InvalidDataException("Missing home estate.");
        if (bytes.Length < 13) throw new InvalidDataException("Truncated home estate header.");
        var savedAt = DateTimeOffset.FromUnixTimeMilliseconds(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(5)));
        if (!FarmGame.TryLoad(islandFixtureHomeMap, bytes, savedAt, out var farm))
            throw new InvalidDataException("Invalid home estate.");
        return farm;
    }

    private IslandSave ReadAccountIsland()
    {
        var farm = ReadIslandEstate();
        var state = JsonSerializer.Deserialize(farm.GoldenIslandSave ?? throw new InvalidDataException("Missing embedded island."),
            IslandJson.Default.IslandSave) ?? throw new InvalidDataException("Empty island progress.");
        Require(state.SharedAccount, "A saved player island must use the estate wallet.");
        state.Account = farm;
        return state;
    }

    private GoldenIslandGame ReadIslandModel(IslandMap map, Func<long> clock, string? visitorEstate = null)
    {
        var farm = ReadIslandEstate();
        return new(map, farm.GoldenIslandSave, farm.Experience, clock, visitorEstate, farm);
    }

    // Standalone fixtures specify their test balance and mainland membership level explicitly.
    // Only regional state goes into the embedded JSON. The three amounts belong to this estate.
    private void InstallIslandFixture(IslandSave state, int? experience = null)
    {
        var farm = Game ?? ReadIslandEstate();
        int xp = experience ?? farm.Experience, beans = state.Coins, shells = state.Potatoes;
        farm.ApplyIslandAccountChange(beans - farm.Coins, shells - farm.BonusCurrency, xp - farm.Experience);
        // Mark mainland medals already earned by the synthetic opening balance before testing
        // an unrelated shop, voyage or construction action against its explicitly funded wallet.
        farm.UpdateAchievements(0);
        farm.ApplyIslandAccountChange(0, 0, xp - farm.Experience);
        farm.ApplyIslandAccountChange(beans - farm.Coins, shells - farm.BonusCurrency, 0);
        state.SharedAccount = true;
        farm.SetGoldenIslandSave(JsonSerializer.Serialize(state, IslandJson.Default.IslandSave));
        Storage!.UserData.Write(IslandFixtureEstate, farm.Save());
    }

    private void InstallVoyageFixture(string path, int departureExperience)
    {
        var state = JsonSerializer.Deserialize(File.ReadAllBytes(path), IslandJson.Default.IslandSave)!;
        InstallIslandFixture(state, checked(departureExperience + state.Experience));
    }
}
