using System.Text.Json;
using MoleWorld.Simulation;

namespace MoleWorld.Client;

public partial class ManorApp
{
    // The photo shutter loads SOUND_019 by filename, outside the numeric sound.plist table.
    private const int CameraShutterSound = -19;
    private const int LadybugFlightSound = -50;
    private MiniGameSoundBank? farmSounds;
    internal MiniGameSoundBank? FarmAudio => farmSounds;
    private Dictionary<string, string>? objectTouchSounds;
    private bool farmAudioSuspended;
    private bool CanPlayFarmSound => !SoundMuted && !farmAudioSuspended && Audio != null;

    // Field and output handlers use sound.plist IDs. GameRoomState's three producers
    // play the object's property.dat "music" instead, including from their ready flags.
    private void OnFarmAction(FarmAction action, int item)
    {
        if (action == FarmAction.Sow && confirmedSowSoundPlayed) return;
        if (action == FarmAction.TendLahm)
        {
            PlayNamedFarmSound((LahmCare)item switch
            {
                LahmCare.Water => "LahmWater",
                LahmCare.CatchWorm => "LahmCatchWorm",
                LahmCare.Fertilize => "LahmFertilize",
                _ => throw new ArgumentOutOfRangeException(nameof(item))
            });
            return;
        }
        int key = action switch
        {
            FarmAction.Sow => 60,
            FarmAction.Water => 32,
            FarmAction.Harvest => 95,
            FarmAction.HarvestAll => 100,
            FarmAction.Collect when item is FarmGame.LumberMillId or FarmGame.MineId or FarmGame.RanchId => item,
            FarmAction.Collect => 99,
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
        PlayFarmSound(key);
    }

    private void PlayFarmSound(int key)
    {
        if (!CanPlayFarmSound) return;
        var bank = FarmSoundBank();
        bank.Play();
        bank.Effect(key);
    }

    private void PlayObjectTouchSound(CatalogItem item)
    {
        string? name = item.Fields.GetValueOrDefault("music");
        if (string.IsNullOrEmpty(name))
        {
            if (item.Type is 6 or 9) PlayFarmSound(32);
            return;
        }
        PlayObjectTouchSound(name);
    }

    private void PlayObjectTouchSound(string name)
    {
        if (!CanPlayFarmSound) return;
        if (objectTouchSounds == null)
        {
            using var data = JsonDocument.Parse(content.Data("FarmObjectTouchSounds"));
            objectTouchSounds = data.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
        }
        if (objectTouchSounds.TryGetValue(name, out var resource)) PlayNamedFarmSound(resource);
    }

    private void PlayNamedFarmSound(string resource)
    {
        if (!CanPlayFarmSound) return;
        var bank = FarmSoundBank();
        bank.Play();
        bank.Effect(resource);
    }

    private MiniGameSoundBank FarmSoundBank() =>
        farmSounds ??= new(Resources, null, [
            (LadybugFlightSound, "FarmLadybugFlight"),
            (146, "FarmObjectTouch_SOUND_084"), (199, "FarmObjectTouch_SOUND_122"),
            (5, "ResidentGreetingB"), (6, "ResidentGreetingC"), (7, "ResidentGreetingD"), (8, "ResidentGreetingE"),
            (191, "ResidentGreetingF"), (192, "FarmObjectTouch_NPC_001J"), (194, "FarmObjectTouch_NPC_001I"), (208, "ResidentGreetingK"),
            (112, "CandyResidentSound112"), (125, "CandyResidentSound125"), (126, "CandyResidentSound126"),
            (127, "CandyResidentSound127"), (128, "CandyResidentSound128"), (130, "CandyResidentSound130"), (138, "CandyResidentSound138"),
            (93, "Scenery_petSound93"), (114, "Scenery_petSound114"), (122, "Scenery_petSound122"),
            (123, "Scenery_petSound123"), (139, "Scenery_petSound139"), (140, "Scenery_petSound140"),
            (161, "Scenery_petSound161"), (201, "Scenery_petSound201"),
            (168, "PutiGreeting168"), (169, "PutiGreeting169"), (217, "PutiGreeting217"),
            (170, "MasonGreetingD"), (171, "MasonGreetingE"), (172, "MasonGreetingF"), (205, "MasonGreetingG"),
            (145, "OscarGreetingC"), (188, "OscarGreetingD"), (189, "OscarGreetingE"), (190, "OscarGreetingF"),
            (19, "YaliGreetingA"), (20, "YaliGreetingB"), (21, "YaliFoodGift"), (173, "YaliGreetingD"),
            (174, "YaliGreetingE"), (175, "YaliGreetingF"), (211, "YaliGreetingG"), (218, "YaliGreetingH"),
            (CameraShutterSound, "CameraShutterSound"), (34, "FriendLikeSound"), (104, "FriendSweepSound"), (105, "FriendAnimalCareSound"),
            (59, "GreenhouseCompose"), (OpenAirCinemaId, "CinemaProjector"),
            (37, "LevelUpCloseSound"), (38, "ManorWindowBack"), (102, "LevelUpBurstSound"), (30, "PrincessBlessing"),
            (39, "EditSound39"), (40, "EditSound40"), (182, "PrincessGreetingD"), (183, "PrincessGreetingE"), (184, "PrincessGreetingG"),
            (33, "BuildingSound33"), (56, "IslandHudFold"), (58, "BuildingSound58"), (32, "FarmGrowingTouch"), (36, "FarmChooseSeed"), (60, "FarmSow"), (95, "FarmHarvest"), (99, "WhaleCollect"),
            (100, "FarmHarvestAll"), (124, "CandyCompose"), (247, "WhaleBabyVoice"), (FarmGame.LumberMillId, "FarmLumberMill"),
            (32015, "ShellTreeTouch"), (32031, "IslandCafeTouch"), (30001, "IslandApartmentTouch"), (30002, "IslandHouseTouch"), (30101, "IslandShopTouch"),
            (FarmGame.MineId, "FarmMine"), (FarmGame.RanchId, "FarmRanch"),
            (14024, "FarmFirepitTouch"), (6005, "FarmClinicTouch"), (14057, "FarmFountainTouch"),
            (10001, "FarmLivestock10001"), (10002, "FarmLivestock10002"), (10003, "FarmLivestock10003"),
            (10004, "FarmLivestock10004"), (10005, "FarmLivestock10005")
        ]);
}
