using WindEngine.Input;
using System.Text.Json;
using WindEngine;
using Vector2 = System.Numerics.Vector2;

internal sealed partial class ManorVerification
{
    internal string? GuestIslandSession { get; init; }

    private IEnumerable<bool> VerifyGuestIsland(bool restart)
    {
        string record=Path.Combine(runRoot,"guest-island-xp.txt");
        if (!restart) PrepareResidentCampaign();
        Tap(new(512,686));
        if (InCampaign) Key(KeyCode.Escape);
        yield return true;
        int xp=Game.Experience;
        if (restart) Require(xp==int.Parse(File.ReadAllText(record)), "the departure manor restored its saved visit XP");
        else Require(Game.Level<5, "visit the level-50 host with a non-member visitor below the owner's level-18 requirement");
        foreach (bool frame in EnterSiltEstate(!restart)) yield return frame;
        Key((KeyCode)'T');
        yield return true;
        var plane=GuestIslandFlightPoint ?? throw new InvalidOperationException("missing friend seaplane");
        Tap(plane);
        yield return true;
        if (!restart) Capture("guest-island-flight");
        Tap(new(612,464));
        Require(!InGuestIsland,"cancelling the original flight prompt stays in the estate");
        Tap(plane); Tap(new(445,464));
        yield return true;
        Require(InGuestIsland,"confirming the friend's seaplane entered the guest island");
        if (restart)
        {
            Require(GuestShellTreeFlag==null,"the same friend's other seasonal estate cannot renew the flag after cold start");
            Tap(new(943,720)); Key((KeyCode)'B');
            Tap(new(570,164)); Key(KeyCode.Space);
            Require(InGuestIsland && !WateringGuestShellTree && Game.Experience==xp,"store, player-house and watering shortcuts grant no guest reward");
            Capture("guest-island-same-owner-after-restart");
        }
        else
        {
            var flag=GuestShellTreeFlag ?? throw new InvalidOperationException("missing first watering flag");
            Capture("guest-island-tree-flag");
            Tap(flag);
            Require(WateringGuestShellTree && Game.Experience==xp,"clicking a flag starts the watering animation without XP");
            base.OnUpdate(TimeSpan.FromSeconds(.8));
            yield return true;
            Capture("guest-island-watering");
            Tap(new(78,713));
            Require(!InGuestIsland && GuestVisitCamera==Vector2.Zero && Game.Experience==xp,"early return goes back to the same coast without a reward");
            Require(ReadIslandEstate().GoldenIslandSave==null,"an interrupted first visit did not start the player's island");
            Tap(plane); Tap(new(445,464));
            yield return true;
            Tap(GuestShellTreeFlag ?? throw new InvalidOperationException("leaving too soon used the flag"));
            for (int i=0;i<45;i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
            Require(WateringGuestShellTree && Game.Experience==xp,"a second full watering sequence is required before payment");
            for (int i=0;i<10 && WateringGuestShellTree;i++) base.OnUpdate(TimeSpan.FromSeconds(.1));
            Require(!WateringGuestShellTree && Game.Experience==xp+200,"two original watering clips awarded precisely 200 mainland XP");
            yield return true;
            Capture("guest-island-watered");
            Require(GuestShellTreeFlag==null,"a second watering flag cannot appear on this visit");
            using var snapshot=JsonDocument.Parse(ReadIslandEstate().GoldenIslandSave!);
            var state=snapshot.RootElement;
            Require(state.GetProperty("GuestShellTrees").GetProperty("silt").GetProperty("Growth").GetInt32()==1
                && state.GetProperty("ShellTreeWateringExperience").GetProperty("manor/home.bin").GetInt32()==200
                && state.GetProperty("Story").GetProperty("LastQuestChapter").GetInt32()==0,"growth, the originating manor receipt and unread first chapter persisted");
            File.WriteAllText(record,Game.Experience.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        Tap(new(78,713));
        yield return true;
        Require(!InGuestIsland && GuestIslandFlightPoint==plane && GuestVisitCamera==Vector2.Zero,
            "the guest island returned to the departure estate's seaplane");
        ExitSiltEstate();
        if (restart)
        {
            Tap(new(81,710)); Tap(new(201,515)); Tap(new(341,148)); Tap(new(540,673));
            yield return true;
            Key((KeyCode)'T'); Tap(new(100,435)); Tap(new(445,464));
            yield return true;
            Require(InGuestIsland && GuestShellTreeFlag.HasValue,"Lele has an independent water flag after Silt was watered");
            Capture("guest-island-lele");
            Tap(new(78,713));
            ExitSiltEstate();
        }
        Console.WriteLine($"Guest island {(restart?"same-day summer after cold start":"winter first visit")}: origin XP={Game.Experience}, returned to manor.");
    }
}
