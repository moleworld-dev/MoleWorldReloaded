"""Verify original per-key timing, registration, transforms and atlas pixels for every imported pet."""
from argparse import ArgumentParser
from hashlib import sha256
import json
from pathlib import Path
from zipfile import ZipFile
from PIL import Image
from import_scenery import ROOT, Sources


def signature(sheet, modules, frames, keys):
    result = []
    pixels = {}
    for frame, ticks, x, y, flags in keys:
        parts = []
        for module, px, py, transform in frames[frame]:
            if module not in pixels:
                left, top, width, height = modules[module]
                pixels[module] = (width, height, sha256(sheet.crop((left, top, left + width, top + height)).tobytes()).digest())
            parts.append((px, py, transform, pixels[module]))
        result.append((ticks, x, y, flags, parts))
    return result


def verify(ipa):
    scenery = ROOT / "assets/scenery"
    catalog = json.loads((scenery / "pets/pet_catalog.json").read_bytes())
    by_name = {}
    key_count = 0
    action_count = 0
    with ZipFile(ipa) as archive:
        src = Sources(archive)
        for item, entry in catalog.items():
            sheet, original_action = src.actions[item]
            m, f, a = src.animation(sheet)
            original = src.sheet(sheet + "iPad.png")
            name = entry["sheet"]
            if name not in by_name:
                new = name.startswith("pet_")
                folder = scenery / "pets" if new else scenery
                metadata = folder / (name + "Motion.json") if new else folder / "data" / (name + ".json")
                by_name[name] = (Image.open(folder / (name + ".png")).convert("RGBA"), json.loads(metadata.read_bytes()))
            packed, data = by_name[name]
            mapping = [(original_action, entry["action"])]
            if item == "14508":
                mapping.append((original_action + 1, entry["greeting"]))
            for old, new in mapping:
                assert data["grounds"][new] == [0, 0]
                assert signature(original, m, f, a[old]) == signature(packed, data["modules"], data["frames"], data["actions"][new]), (item, old)
                key_count += len(a[old])
                action_count += 1
    print(f"{len(catalog)} animal IDs, {action_count} actions, {key_count} keys match original timing, transforms, origins and RGBA modules")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    verify(parser.parse_args().ipa)
