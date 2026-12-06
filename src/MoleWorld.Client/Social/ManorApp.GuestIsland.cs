using System.Text.Json;
using MoleWorld.Client.Regions;
using Vector2 = System.Numerics.Vector2;
using WindEngine;

namespace MoleWorld.Client;

public partial class ManorApp
{
    internal static Rect MainlandPlaneZone => IslandPlane;
    internal bool InGuestIsland => page == Page.Visits && visits.GuestIslandOpen;
    internal bool WateringGuestShellTree => InGuestIsland && visits.WateringGuestTree;
    internal Vector2? GuestShellTreeFlag => InGuestIsland ? visits.GuestTreePoint : null;
    internal Vector2? GuestIslandFlightPoint => page == Page.Visits ? visits.GuestFlightPoint : null;

    private GoldenIslandGuestView? OpenGuestIsland(string owner)
    {
        string? data = Game.GoldenIslandSave;
        var map = JsonSerializer.Deserialize(content.Data("GoldenIslandMap"), IslandJson.Default.IslandMap)
            ?? throw new InvalidDataException("Golden Island map is empty");
        var model = new GoldenIslandGame(map, data, Game.Experience,
            () => CurrentTime.ToUnixTimeSeconds(), visitorEstate: SaveKey, account: Game);
        var ledger = model.State.ShellTreeWateringExperience;
        ledger[SaveKey] = Math.Max(ledger.GetValueOrDefault(SaveKey), Game.IslandWateringExperienceCredited);
        if (data == null) model.State.Story = new IslandStoryProgress();
        return new(content,model,owner,SaveGuestShellTreeWater);
    }
}
