"""Extract the retail iPad single-field selector and crop information controls."""
from pathlib import Path, PurePosixPath
import json
import plistlib
import sys
from zipfile import ZipFile

from wind_strings import write_strings

from PIL import Image
from legacy_textures import atlas_frame, decode_texture


def export(archive):
    out = Path(__file__).resolve().parents[1] / "assets/ui/field"
    out.mkdir(parents=True, exist_ok=True)
    root = PurePosixPath("Payload/MoleWorld.app")
    frames = {
        "buttonsiPad": {"cropstoreback": "Edge", "cropstoretop": "Header", "editdelete1": "Delete"},
        "commonui": {
            "cropitemback": "Item", "cropitemback1": "Stats", "cropitemback_1": "Locked",
            "croptimeback": "Timer", "cropinfoback": "Info", "progressbarback": "Bar",
            "buttonclose1": "Close", "xp": "Xp", "gold": "Gold", "vipgold": "Shell",
            "item_flower": "Flower", "buildinginfoback": "Note",
        },
        "zh-Hans.lproj/buttons_localiPad": {
            "title_crops": "Crops", "title_flower": "Flowers", "title_fruit": "Fruit", "buttonusemoney1": "Quick",
            "buttongather1": "GatherAll", "buttonplant1": "PlantAll",
        },
    }
    with ZipFile(archive) as ipa:
        for source, names in frames.items():
            path = root / source
            table = plistlib.loads(ipa.read(str(path.with_suffix(".plist"))))
            image = decode_texture(ipa.read(str(path.parent / table["metadata"]["textureFileName"])))
            for key, name in names.items():
                atlas_frame(image, table["frames"][key + ".png"]).save(out / f"Field{name}.png")
        decode_texture(ipa.read(str(root / "progressbariPad.png"))).save(out / "FieldProgress.png")
        crops = plistlib.loads(ipa.read(str(root / "cropsuiiPhone-hd.plist")))
        sheet = decode_texture(ipa.read(str(root / crops["metadata"]["textureFileName"])))
        marks = []
        for key, row in sorted(crops["frames"].items()):
            if key.endswith("_m.png") and key[:-6].isdigit():
                marks.append((int(key[:-6]), atlas_frame(sheet, row)))
        marker_sheet = Image.new("RGBA", (sum(im.width for _, im in marks), max(im.height for _, im in marks)))
        positions, x = {}, 0
        for plant, im in marks:
            marker_sheet.paste(im, (x, 0))
            positions[plant] = [x, 0, im.width, im.height]
            x += im.width
        marker_sheet.save(out / "FieldFlowerMarks.png")
        (out / "FieldFlowerRegions.json").write_text(json.dumps(positions) + "\n", encoding="utf8")
        strings = plistlib.loads(ipa.read(str(root / "zh-Hans.lproj/Localizable.strings")))
        keys = ["TIME_LEFT", "HOUR", "HOURS", "MINUTE", "MINUTES", "SECOND", "SECONDS",
                "VIPGOLD_QUICK_WORK", "REQUIRES_LEVEL", "REQUIRES_LEVEL_CROP",
                "NO_IDLE_FARMER", "NO_GOLD_TITLE", "NO_VIPGOLD_TITLE", "REQUIRES_ANOTHER_OBJECT",
                "NO_IDLE_FARMER_MESSAGE", "NO_GOLD_CONTENT", "NO_VIPGOLD_MESSAGE", "NO_REQUIRE_MESSAGE",
                "REMOVE_CROP_CONTENT", "REMOVE_FLOWER_CONTENT", "USE_VIPGOLD_CONTENT", "FLOWER_SEED_USING_VIPGOLD",
                "NO_MATURE_CROPS_MESSAGE", "NO_MATURE_FLOWERS_MESSAGE", "NO_MATURE_FRUIT_MESSAGE",
                "NO_IMMATURE_CROPS_MESSAGE", "NO_IMMATURE_FLOWERS_MESSAGE", "NO_UNFINISHED_BUILDINGS_MESSAGE",
                "NO_OUTPUT_MESSAGE", "ONE_KEY_PLANT_FLOWERS_MESSAGE", "ONE_KEY_PLANT_CROPS_MESSAGE",
                "ONE_KEY_ACCELERATE_BUILDING_MESSAGE", "NEED_VIP_LEVEL_TIPS",
                "WILT_WARN_TITLE", "WILT_WARN_CONTENT", "WILT_WARN_TIP",
                "USE_VIPGOLD_TITLE", "USE_VIPGOLD_TO_REVIVE", "NO_VIPGOLD_CONTENT", "FINISH_ALL_DAILYQUEST_TIPS", "NO_QUEST_TIP",
                "PENGUIN_CANDY_HINT", "STATUE_CANDY_HINT", "HAMBERGER_CANDY_HINT", "SNOWMAN_CANDY_HINT"]
        write_strings(out / "FieldStrings.txt", {k: strings[k] for k in keys})


if __name__ == "__main__":
    export(sys.argv[1])
