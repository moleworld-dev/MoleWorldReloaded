"""Extract the 5.5.0 iPad water-tower panels, gifts and seven original ASprite actions."""
import argparse
import hashlib
from pathlib import Path, PurePosixPath
import plistlib
from zipfile import ZipFile

from wind_strings import write_strings

from import_scenery.import_scenery import Sources, compact_sheet
from import_story.table_reader import read_table
from legacy_textures import atlas_frame


ROOT = Path(__file__).resolve().parents[1]
ATLASES = {
    "buttonsiPad": ["cropstoreback"],
    "commonui": "cropinfoback buildinginfoback progressbarback croptimeback playgameback buttonclose1 npcalarm vipgold".split(),
    "ShareUIAddtion": ["waterdrop", "lelegift", "watertower_rewardback"],
    "zh-Hans.lproj/buttons_localiPad": "bulletin_get_reward buttonconfirm1 watertower_title watertower_subtitle".split(),
}
GEMS = (100013, 100011, 100003, 100002)
GIFTS = (14968, 14969, 14971)
LOCALIZED = ("TIME_LEFT", "WATER_TOWER_COUNT_DOWN_HINT", "WATER_YIELD", "WATER_YIELD_NOT_ENOUGH",
             "WATER_TOWER_EXPIRE", "DISCARD_FIRST_CHARGE_GIFTS")
ACTIONS = ("14956", "14956_1", "14956_2", "14956_3", "14956_4", "14956_5", "14956_kettle")


def export(ipa, output):
    output.mkdir(exist_ok=True, parents=True)
    with ZipFile(ipa) as archive:
        src = Sources(archive)
        sheets = {atlas: {key + ".png": {"waterdrop": "WaterTowerVisitDrop", "vipgold": "WaterTower_704"}
                          .get(key, "WaterTower_" + key) for key in frames} for atlas, frames in ATLASES.items()}
        sheets["couponsiPad"] = {hashlib.md5(str(gem).encode("ascii")).hexdigest() + ".png": f"WaterTower_{gem}"
                                 for gem in GEMS}
        for atlas, frames in sheets.items():
            info = plistlib.loads(src.read(atlas + ".plist"))
            texture = PurePosixPath(atlas).parent / info["metadata"]["textureFileName"]
            sheet = src.sheet(str(texture))
            for frame, key in frames.items():
                atlas_frame(sheet, info["frames"][frame]).save(output / (key + ".png"), optimize=True)
        src.sheet("progressbariPad.png").save(output / "WaterTower_progressbar.png", optimize=True)
        props = {int(row["ID"]): row for row in read_table(archive, "property.dat")}
        for gift in GIFTS:
            image, _ = src.object_image(gift, props[gift])
            image.save(output / f"WaterTower_{gift}.png", optimize=True)

        sheet = "mainvillage2_asprite"
        bindings = []
        for action, name in enumerate(ACTIONS, start=22):
            if src.actions[name] != (sheet, action):
                raise ValueError(f"Unexpected action for {name}: {src.actions[name]}")
            bindings.append((name, action, None))
        compact_sheet(src, sheet, bindings, output, resource="WaterTowerActor")
        localized = plistlib.loads(src.read("zh-Hans.lproj/Localizable.strings"))
        strings = {key: localized[key] for key in LOCALIZED}
        tower = next(row for row in read_table(archive, "zh-Hans.lproj/property_description.dat") if row["ID"] == "14956")
        strings.update(name=tower["name"], description=tower["description"])
        write_strings(output / "WaterTowerText.txt", strings)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets/ui/water-tower")
    args = parser.parse_args()
    export(args.ipa, args.output)
