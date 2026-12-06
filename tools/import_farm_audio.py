"""Decode the original samples used by manor and Golden Island object interactions.

Native call sites (MoleWorld ARM executable in the input IPA):
* Farm.onCropSelected (0x487A8), FlowerFarm.onCropSelected (0x1BE484), and
  FruitFarm.onCropSelected (0x23034C) play 60. BuildingView.cropSelected does
  the same once per batch at 0xD6306.
* Farm.processTouched4Sound plays 32 at 0x4A88A on a regular field touch.
  CropViewLayer.table:cellTouched: plays 36 before the seed callback.
  PlantingTask.executeTask (0xA2CE0) animates the resident watering.
* Farm.harvest: (0x49A44), FlowerFarm.harvest: (0x1BD8C0) and FruitFarm.harvest:
  (0x22F770) use 95 for an individual harvest. BuildingView.harvestOnekey:
  (0xD58CC) passes the batch argument to suppress this sound; the crop-all
  handler plays 100 at 0xD588A once it has a nonempty batch.
* OutputHanlder.onGifFlagTouched: (0x14C484) and Animal.exitGiftMode (0xDD4F0)
  use 99 on collection. Building.onGameFlagTouched: (0xB1BB8) instead calls
  processTouched4Sound and GameRoomState.processAffactFunction for a mill, mine
  or ranch output flag. Object.processTouched4Sound (0x3F7F8) plays the data
  field populated by GameData.parseObjectData at 0x6F148.
"""
import argparse
import hashlib
import json
from pathlib import Path
import plistlib
import subprocess
from tempfile import TemporaryDirectory
import wave
from zipfile import ZipFile

import imageio_ffmpeg
from import_story.table_reader import APP_ROOT, read_table


ASSETS = Path(__file__).resolve().parents[1] / "assets"
# PCM for IDs 192 and 194 already ships in FarmObjectTouch_NPC_001J and _001I.
RESIDENT_GREETING_CLIPS = {5: "ResidentGreetingB", 6: "ResidentGreetingC", 7: "ResidentGreetingD",
                          8: "ResidentGreetingE", 191: "ResidentGreetingF", 208: "ResidentGreetingK"}


def decode_wav(source, destination):
    subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                    "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le", str(destination)],
                   input=source, check=True)


def pcm_fingerprint(path):
    with wave.open(str(path), "rb") as sound:
        return sound.getparams(), hashlib.sha256(sound.readframes(sound.getnframes())).digest()


def import_object_touch_sounds(archive, rows, clips, output):
    names = sorted({row["music"] for row in rows if row.get("music")})
    # Keep established resource IDs and deduplicate other sources by actual PCM data.
    known = {source: resource for resource, source in clips.items()}
    known["SOUND_247.mp3"] = "WhaleBabyVoice"
    manifest = json.loads((ASSETS / "main.pack.json").read_text(encoding="utf-8"))
    existing = {}
    for entry in manifest["resources"]:
        resource = entry["id"]
        path = ASSETS / entry["source"]
        if entry["type"] == "wind.sound" and not resource.startswith("FarmObjectTouch_") and path.is_file():
            existing.setdefault(pcm_fingerprint(path), resource)

    mapping = {}
    added_bytes = added_count = 0
    with TemporaryDirectory(dir=output) as folder:
        for name in names:
            filename = name + ".mp3"
            source = archive.read(APP_ROOT + filename)
            if filename in known:
                mapping[name] = known[filename]
                continue
            decoded = Path(folder) / "clip.wav"
            decode_wav(source, decoded)
            fingerprint = pcm_fingerprint(decoded)
            if fingerprint not in existing:
                resource = "FarmObjectTouch_" + name
                added_bytes += decoded.stat().st_size
                added_count += 1
                decoded.replace(output / (resource + ".wav"))
                existing[fingerprint] = resource
            mapping[name] = existing[fingerprint]
    (output / "FarmObjectTouchSounds.json").write_text(json.dumps(mapping, indent=2) + "\n", encoding="utf-8")
    print(f"{len(mapping)} object touch sources, {added_count} unique new clips, {added_bytes} new WAV bytes")


def generate(ipa, output):
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        files = {name.rsplit("/", 1)[-1]: name for name in archive.namelist()}
        sound_table = plistlib.loads(archive.read(files["sound.plist"]))
        sounds = {int(row["ID"]): row["Name"] for row in sound_table}
        ui = {32: "FarmGrowingTouch", 34: "FriendLikeSound", 36: "FarmChooseSeed", 56: "IslandHudFold", 60: "FarmSow", 95: "FarmHarvest", 100: "FarmHarvestAll",
              37: "LevelUpCloseSound", 38: "ManorWindowBack", 102: "LevelUpBurstSound", 30: "PrincessBlessing",
              182: "PrincessGreetingD", 183: "PrincessGreetingE", 184: "PrincessGreetingG",
              145: "OscarGreetingC", 188: "OscarGreetingD", 189: "OscarGreetingE", 190: "OscarGreetingF",
              170: "MasonGreetingD", 171: "MasonGreetingE", 172: "MasonGreetingF", 205: "MasonGreetingG",
              19: "YaliGreetingA", 20: "YaliGreetingB", 21: "YaliFoodGift", 173: "YaliGreetingD",
              174: "YaliGreetingE", 175: "YaliGreetingF", 211: "YaliGreetingG", 218: "YaliGreetingH"}
        ui.update(RESIDENT_GREETING_CLIPS)
        clips = {dest: sounds[key] for key, dest in ui.items()}
        clips["FarmLadybugFlight"] = "SOUND_050.mp3"
        # The special-object gift handler's sound 99 already ships as WhaleCollect.wav.
        assert sounds[99] == "UI_020.mp3"
        structures = {6003: "FarmLumberMill", 6004: "FarmMine", 6005: "FarmClinicTouch", 6006: "FarmRanch",
                      14024: "FarmFirepitTouch", 14057: "FarmFountainTouch"}
        items = {int(row["ID"]): row for row in read_table(archive, "property.dat")}
        assert items[14057]["music"] == items[14060]["music"]
        clips.update({dest: items[key]["music"] + ".mp3" for key, dest in structures.items()})
        # The six fixed livestock use Object.processTouched and share five calls.
        assert items[10005]["music"] == items[10006]["music"]
        clips.update({f"FarmLivestock{key}": items[key]["music"] + ".mp3" for key in range(10001, 10006)})
        island = {int(row["ID"]): row for row in read_table(archive, "propertyHV.dat")}
        island_buildings = {30001: "IslandApartmentTouch", 30002: "IslandHouseTouch", 30101: "IslandShopTouch"}
        assert len({island[key]["music"] for key in range(30101, 30106)}) == 1
        clips.update({dest: island[key]["music"] + ".mp3" for key, dest in island_buildings.items()})
        for dest, source in clips.items():
            decode_wav(archive.read(files[source]), output / (dest + ".wav"))
            print(f"{dest} <- {source}")
        import_object_touch_sounds(archive, (*items.values(), *island.values()), clips, output)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ASSETS / "farm_audio")
    args = parser.parse_args()
    generate(args.ipa, args.output)
