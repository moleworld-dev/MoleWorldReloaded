"""Restore Golden Island's authored decoration ASprite actions."""

from collections import defaultdict
import json
from pathlib import Path
import struct

from import_scenery.import_scenery import compact_sheet, moving_action, write_json

ROOT = Path(__file__).resolve().parents[2]


def import_decor_motion(source, decorations, output):
    scenery = json.loads((ROOT / "assets/scenery/presentation.json").read_bytes())
    # ObjectManager.hasTouchingAnimation (0x479FC) returns whether to play the next action on touch.
    touching = set(struct.unpack_from("<31I", source.read("MoleWorld"), 0x908EB4 - 0x4000))
    bindings = {}
    new_sheets = defaultdict(list)
    for entry in decorations:
        key = str(entry["id"])
        rest = entry.get("restPlace")
        if rest not in (3, 4) or key not in source.actions:
            continue
        sheet, idle = source.actions[key]
        actions = source.animation(sheet)[2]
        touch = entry["id"] in touching
        if not touch and not moving_action(actions[idle]):
            continue

        # StableAnimation.addAnimation:finish: (0xF5B60) retains the static base of type 3.
        overlay = rest == 3
        if overlay:
            width, height = entry["width"], entry["height"]
            ox = entry["pixelsWide"] * height / (width + height) + 30 * (width - height)
            oy = entry["pixelsHigh"] - 15 * (width + height)
        else:
            ox, oy = (-value for value in source.action_still(key)[2])
        origin = dict(overlay=overlay, ox=ox, oy=oy)

        placed = scenery["placed"].get(key)
        interaction = scenery["interactions"].get(key)
        if placed and all(placed[k] == v for k, v in origin.items()) and (
            not touch or interaction and interaction["sheet"] == placed["sheet"]
        ):
            name = "Scenery_" + placed["sheet"]
            bindings[key] = dict(sheet=name, metadata=name + "_data", action=placed["action"], **origin)
            if touch:
                bindings[key]["touchAction"] = interaction["action"]
        else:
            new_sheets[sheet].append((key, idle, origin))
            if touch:
                new_sheets[sheet].append(("touch_" + key, idle + 1, None))

    for sheet, rows in sorted(new_sheets.items()):
        name = "GoldenIslandMotion_" + sheet.removesuffix("_asprite")
        packed = compact_sheet(source, sheet, rows, output, resource=name)
        for key, _, _ in rows:
            if key.startswith("touch_"):
                continue
            bindings[key] = dict(packed[key], metadata=name + "Motion")
            if (interaction := packed.get("touch_" + key)) is not None:
                bindings[key]["touchAction"] = interaction["action"]

    write_json(output / "IslandDecorMotion.json", dict(sorted(bindings.items(), key=lambda item: int(item[0]))))
    print(f"{len(bindings)} original decoration motions across {len(new_sheets)} newly packed sheets")
