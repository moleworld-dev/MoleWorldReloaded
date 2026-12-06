"""Import original daily manor requirements and payout units used by DailyQuest."""

import argparse
import json
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile
from table_reader import APP_ROOT, read_table

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture


def read_quests(archive):
    result = []
    for row in read_table(archive, "DailyQuest.dat"):
        if "cli_step" in row:
            action, objects, quantity = "visit", [], int(row["act_condition"])
        else:
            field, value = next((k, v) for k, v in row.items() if k.startswith("req_"))
            left, right = value.split("/")
            action = {"req_work": "work", "req_building": "build", "req_harvest": "harvest",
                      "req_game": "game"}[field]
            objects, quantity = [int(x) for x in left.split(";")], int(right)
        result.append(dict(id=int(row["ID"]), category=int(row["type"]), level=int(row["take_level"]),
                           action=action, objects=objects, quantity=quantity, xp=int(row.get("rew_exp", 0)),
                           # DailyQuest.postCurrentQuest calls rewardXP:gold: with rewardPotato.
                           gold=int(row.get("rew_potato", 0))))
    return result


def calendar_art(archive, output):
    output.mkdir(parents=True, exist_ok=True)
    for prefix, entries in {
        "ActivityCenter": {"today_back.png": "DailyToday", "days_bak.png": "DailyCell", "daily_sign_back.png": "DailyCalendar"},
        "ShareUIAddtion": {"food_print.png": "DailyFootprint"},
        "zh-Hans.lproj/buttons_localiPad": {"daily_sign.png": "DailySignTitle"},
    }.items():
        path = Path(prefix + ".plist")
        data = plistlib.loads(archive.read(APP_ROOT + path.as_posix()))
        name = (path.parent / data["metadata"]["textureFileName"]).as_posix()
        texture = decode_texture(archive.read(APP_ROOT + name))
        for original, asset in entries.items():
            atlas_frame(texture, data["frames"][original]).save(output / (asset + ".png"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--out", type=Path, default=ROOT / "src/MoleWorld.Simulation/Data/DailyManorQuests.json")
    parser.add_argument("--images", type=Path, default=ROOT / "assets/story/Images")
    args = parser.parse_args()
    with ZipFile(args.ipa) as archive:
        quests = read_quests(archive)
        calendar_art(archive, args.images)
    args.out.write_text(json.dumps(quests, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
    print(f"{len(quests)} daily manor quests")
