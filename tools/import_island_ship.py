"""Extract the original iPad DiscoveryShipView and NewRewardsLayer artwork."""
import json
import plistlib
import sys
from io import BytesIO
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from PIL import Image
from import_story.table_reader import read_table
from legacy_textures import atlas_frame, decode_texture

SHEETS = {
    "ShareUIAddtion": "cafe_rewardsBoard",
    "buttonsiPad": "cropstoreback",
    "commonui": "buildinginfoback buttonclose1 cropinfoback croptimeback gold progressbarback vipgold xp finishalarm",
    "hv_ui1iPad": "add buttonBackground button_fix_ship discover_sail_tag discover_select_map discover_treasure minus mole_big mole_frame star unlock_map",
    "zh-Hans.lproj/buttons_localiPad": "buttonshop1 buttonusemoney1",
    "zh-Hans.lproj/hv_buttons_localiPad": "discover_buttonExplore discover_getItem discover_sandGarden discover_treeOcean discover_volCano",
}
KEYS = ("NO_VIPGOLD_CONTENT USE_VIPGOLD_RELEASE_SHIP TIME_LEFT USE_VIPGOLD_UPGRADE_CONTENT "
        "MOLE_SHORTAGE_HINT LOCK_SEARCH_MAP NOT_HAVE_SEARCH_MAP DISCOVER_SEACH_WARNING "
        "USE_VIPGOLD_SAIL_CONTENT NO_GOLD_CONTENT NO_VIP_LEVEL_ONLINE ONLINE_TIME_LEFT "
        "ONLINE_INFO NO_ONLINE_TIME_WARNING").split()


def export(ipa):
    package = PurePosixPath("Payload/MoleWorld.app")
    out = Path(__file__).resolve().parents[1] / "assets/regions/island-ship"
    out.mkdir(parents=True, exist_ok=True)
    images = {}
    with ZipFile(ipa) as z:
        for name, keys in SHEETS.items():
            path = package / name
            doc = plistlib.loads(z.read(str(path.with_suffix(".plist"))))
            sheet = decode_texture(z.read(str(path.parent / doc["metadata"]["textureFileName"])))
            if name == "hv_ui1iPad":
                atlas_frame(sheet, doc["frames"]["online_gift.png"]).save(out / "IslandOnlineGift.png")
            for frame in keys.split():
                images[frame] = atlas_frame(sheet, doc["frames"][frame + ".png"])
        images["progressbariPad"] = Image.open(BytesIO(z.read(str(package / "progressbariPad.png")))).convert("RGBA")
        strings = plistlib.loads(z.read(str(package / "zh-Hans.lproj/Localizable.strings")))
        prop = next(r for r in read_table(z, "zh-Hans.lproj/property_descriptionHV.dat") if int(r["ID"]) == 34001)
    strings = {key: strings[key] for key in KEYS} | {"name": prop["name"], "description": prop["description"]}
    positions, frames = {}, {}
    x = y = height = 0
    for key, picture in sorted(images.items(), key=lambda pair: -pair[1].height):
        if x + picture.width > 1024:
            x, y, height = 0, y + height + 2, 0
        positions[key] = (x, y)
        frames[key] = [x, y, picture.width, picture.height]
        x += picture.width + 2
        height = max(height, picture.height)
    atlas = Image.new("RGBA", (1024, y + height))
    for key, picture in images.items():
        atlas.paste(picture, positions[key])
    atlas.save(out / "IslandShipAtlas.png")
    (out / "IslandShipArt.json").write_text(json.dumps(dict(frames=frames, strings=strings),
        ensure_ascii=False, separators=(",", ":"))+"\n", encoding="utf8")


if __name__ == "__main__":
    export(sys.argv[1])
