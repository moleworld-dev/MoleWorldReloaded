"""Import the flower studio's complete recipe table and its original iPad controls."""

import argparse
import json
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

from table_reader import APP_ROOT, read_plist

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture


def main(ipa):
    with ZipFile(ipa) as archive:
        model = read_plist(archive, "113_0.dat")
        recipes = []
        for row in model.values():
            items = [list(map(int, pair.split("/"))) for pair in row["flowerIdcount"].split(";") if pair]
            if not items or len({key for key, _ in items}) != len(items) or any(n <= 0 for _, n in items):
                raise ValueError(f"Malformed flower recipe {row}")
            recipes.append(dict(id=row["bouquetId"], materials=items))
        # The original puts the three-flower group first. IDs break ties deterministically offline.
        recipes.sort(key=lambda recipe: (len(recipe["materials"]) < 3, recipe["id"]))
        if sorted(x["id"] for x in recipes) != list(range(3201, 3226)):
            raise ValueError("Unexpected studio products")
        (ROOT / "src/MoleWorld.Simulation/Data/Bouquets.json").write_text(
            json.dumps(recipes, separators=(",", ":")) + "\n", encoding="utf-8")
        for path, entries in {
            "buttonsiPad": {"storeback.png": "StudioRibbon"},
            "zh-Hans.lproj/buttons_localiPad": {"title_studio.png": "StudioTitle"},
            "commonui": {"item_bouquet.png": "StudioBouquet", "item_flower02.png": "StudioFlower"},
        }.items():
            data = plistlib.loads(archive.read(APP_ROOT + path + ".plist"))
            texture_path = (Path(path).parent / data["metadata"]["textureFileName"]).as_posix()
            texture = decode_texture(archive.read(APP_ROOT + texture_path))
            for old, new in entries.items():
                atlas_frame(texture, data["frames"][old]).save(ROOT / f"assets/story/Images/{new}.png")
    print(f"Imported {len(recipes)} bouquet recipes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    main(parser.parse_args().ipa)
