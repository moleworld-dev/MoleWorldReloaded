using WindEngine.Input;
using MoleWorld.Client.Regions;
using WindEngine;

internal sealed partial class ManorVerification
{
    private IEnumerable<bool> VerifyIslandApartment(bool reload, Action travel)
    {
        IslandSave Read() => ReadAccountIsland();
        string proof = Path.Combine(runRoot, "apartment-queue.txt");
        if (!reload)
        {
            int gate = IslandStoryLevelXp(18);
            Require(Game.BeginFishing() && Game.CompleteFishing(1, gate - Game.Experience), "Unlock the original island flight");
        }
        travel();
        if (!reload) FinishIslandStory(1);
        yield return true;
        var before = Read();
        // The apartment's roof sits left of the spawn on the original island. Its lower half avoids the HUD.
        Tap(new(184, 298));
        Require(PlayingFarmSound(30001),"Apartment body starts its original SOUND_071");
        yield return true;
        Require(InIslandApartment && Read().Hiring == before.Hiring && Read().Potatoes == before.Potatoes,
            "Opening the original apartment does not hire anyone or spend shells");
        if (reload)
        {
            string restored = $"{before.Staff},{before.Hiring},{before.HireReady},{before.Potatoes},{before.Coins}";
            Require(restored == File.ReadAllText(proof), "The Windows player restored the queue, its deadline and both balances");
            Capture("island-apartment-restored");
            yield break;
        }
        var empty = Capture("island-apartment-empty");
        MatchScreenArt(empty, "IslandApartmentCall", 796, 507, 8);
        MatchScreenArt(empty, "IslandApartmentShop", 862, 627, 8);
        MatchScreenArt(empty, "IslandApartmentSmall", 859, 113, 8);
        for (int i = 0; i < 5; ++i) Tap(new(858, 545));
        var queued = Read();
        Require(queued.Hiring == 5 && queued.Staff == before.Staff && queued.HireReady > DateTimeOffset.UtcNow.ToUnixTimeSeconds() &&
            queued.Potatoes == before.Potatoes, "Recruit button enqueues five workers free of charge");
        yield return true; Capture("island-apartment-full");
        Tap(new(858, 545)); yield return true; Capture("island-apartment-limit");
        Tap(new(520, 464));
        Require(Read().Hiring == 5, "The original five-place limit does not change the queue");
        Tap(new(766, 679)); yield return true;
        MatchScreenArt(Capture("island-apartment-accelerate"), "TravelConfirm", 386, 438, 8);
        Tap(new(612, 464));
        Require(Read().Potatoes == queued.Potatoes && Read().Staff == before.Staff, "Cancelling acceleration costs nothing");
        Tap(new(766, 679)); Tap(new(447, 464));
        var paid = Read();
        Require(paid.Hiring == 4 && paid.Staff == before.Staff + 1 && paid.Potatoes == queued.Potatoes - 5 &&
            paid.Coins == queued.Coins, "Confirming charges five shells for the first worker only");
        Tap(new(928, 679)); yield return true;
        Capture("island-apartment-shell-store");
        Require(ActiveIslandView?.SelectedIslandShell is { Id: 1, Count: 20 },
            "ApartmentView opens the first shell pack.");
        Key(KeyCode.Escape); Key(KeyCode.Escape);
        Require(InIslandApartment && Read().Coins == paid.Coins && Read().Potatoes == paid.Potatoes,
            "Leaving the store restores the apartment with both balances unchanged.");
        Tap(new(976, 49));
        Require(!InIslandApartment, "The original close button returns to the island");
        Key(KeyCode.Escape);
        Require(InManor, "Return to the main manor with the apartment queue running");
        File.WriteAllText(proof, $"{paid.Staff},{paid.Hiring},{paid.HireReady},{paid.Potatoes},{paid.Coins}");
    }
}
