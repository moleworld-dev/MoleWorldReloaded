"""Import portable AnimalAnimation actors and reuse the existing StableAnimation livestock atlases."""
import argparse
from collections import defaultdict
import json
from pathlib import Path
import plistlib
import subprocess
from zipfile import ZipFile

import imageio_ffmpeg
from import_scenery import ROOT, Sources, compact_sheet, read_table, write_json


def generate(ipa, output):
    output.mkdir(parents=True, exist_ok=True)
    placed = json.loads((output.parent / "presentation.json").read_text(encoding="utf-8"))["placed"]
    animals = {}
    sheets = defaultdict(list)
    with ZipFile(ipa) as archive:
        source = Sources(archive)
        for item in read_table(archive, "property.dat"):
            key = str(item["ID"])
            number = int(key)
            livestock = item.get("type") == "10" or number == 14164
            roaming = item.get("type") == "14" and item.get("rest_place") == "2" and number > 1307
            if not (livestock or roaming) or key not in source.actions:
                continue
            sheet, action = source.actions[key]
            image, _, (left, top) = source.action_still(key)
            data = {"bounds": [left, top, image.width, image.height]}
            animals[key] = data
            if livestock:
                ref = placed[key]
                data.update(sheet=ref["sheet"], action=ref["action"], metadata=ref["sheet"] + "_data")
            else:
                sheets[sheet].append((key, action, None))
                if number == 14508:
                    sheets[sheet].append(("turtleHello", action + 1, None))
        for sheet, bindings in sheets.items():
            name = "pet_" + sheet.removesuffix("_asprite")
            entries = compact_sheet(source, sheet, bindings, output, name)
            for key, entry in entries.items():
                if key == "turtleHello":
                    animals["14508"]["greeting"] = entry["action"]
                else:
                    animals[key].update(entry, metadata=name + "Motion")
        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(source.read("sound.plist"))}
        for key in [93, 114, 122, 123, 139, 140, 161, 201]:
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le", str(output / f"petSound{key}.wav")],
                           input=source.read(sounds[key]), check=True)
    write_json(output / "pet_catalog.json", animals)
    print(f"{len(animals)} animal IDs, {len(sheets)} actor sheets, 8 greeting sounds")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets/scenery/pets")
    args = parser.parse_args()
    generate(args.ipa, args.output)
