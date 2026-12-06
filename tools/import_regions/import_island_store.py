"""Extract the island's shop offers, retail map icons and localized lock messages."""
import argparse
import json
import plistlib
from pathlib import Path
from zipfile import ZipFile

from PIL import Image
from import_golden_island import ROOT, Sources, read_table
from legacy_textures import atlas_frame

# The client requires a nonzero subgroup. These three source rows omit it.
OFFLINE_GROUPS = {22028: 16, 22029: 16, 22030: 15}


def build(ipa, output):
    output.mkdir(parents=True, exist_ok=True)
    island = json.loads((ROOT / "assets/regions/golden-island/GoldenIslandMap.json").read_bytes())["economy"]
    objects = {x["id"]: x for group in ("buildings", "decor") for x in island[group]}
    native = set(range(20201, 20205)) | set(range(25001, 25006)) | set(range(31001, 31005))
    native.update(x["id"] for x in island["voyages"]["fragments"] if x["store"])
    pictures, offers = {}, []
    with ZipFile(ipa) as z:
        src = Sources(z)
        for n in ("hv_store1iPad", "hv_store2iPad", "hv_goodsiPad"):
            src.frames[n] = plistlib.loads(src.read(n + ".plist"))
        strings = plistlib.loads(src.read("zh-Hans.lproj/Localizable.strings"))
        names = {int(q["ID"]): q for q in read_table(z, "zh-Hans.lproj/property_descriptionHV.dat")}
        buttons = plistlib.loads(src.read("buttonsiPad.plist"))
        pictures["island6"] = atlas_frame(src.sheet(buttons["metadata"]["textureFileName"]),
                                           buttons["frames"]["storeMenuType_newisland_6.png"])
        for row in read_table(z, "propertyHV.dat"):
            ident = int(row["ID"])
            number = lambda key: int(row.get(key, 0))
            group = number("shop_type")
            if group not in (1, 2, 3):
                continue
            if ident in objects:
                art, source = (objects[ident][k] for k in ("art", "source"))
            elif ident in native:
                art = ""
                pictures[str(ident)], source = src.object_image(ident, row)
            else:
                raise ValueError(f"Shop offer {ident} has no island purchase path")
            subgroup = number("shop_sub_type")
            shelf = 4 if group == 3 else 6 * group - 2 + subgroup if subgroup else OFFLINE_GROUPS[ident]
            offers.append(dict(id=ident, name=names[ident]["name"], description=names[ident].get("description", ""),
                               art=art, source=source, group=shelf, shopType=group, shopSubType=subgroup,
                               level=number("level"), coins=number("cost_gold"), shells=number("cost_vip_gold"),
                               kind=number("type"), duration=number("wilt_time"), gold=number("out_gold"), vipOnly=number("vip_only"),
                               xp=number("out_exp"), required=number("req_id"), featured=bool(number("store_able") & 2)))
            if group != 3 and not subgroup:
                offers[-1]["groupSource"] = "offline"
    rects, positions = {}, []
    x = y = height = 0
    for name, pic in pictures.items():
        if x + pic.width > 768:
            x = 0
            y += height + 2
            height = 0
        rects[name] = [x, y, pic.width, pic.height]
        positions.append((pic, (x, y)))
        x += pic.width + 2
        height = max(height, pic.height)
    atlas = Image.new("RGBA", (768, y + height))
    for pic, pos in positions:
        atlas.paste(pic, pos)
    atlas.save(output / "IslandStoreOffers.png")
    keys = ("STORE_MENU_NAME_NEWISLAND_6", "REQUIRES_LEVEL_CROP", "NO_GOLD_CONTENT", "NO_REQUIRE_MESSAGE",
            "ALREADY_PLACED_MESSAGE", "NO_VIPGOLD_MESSAGE", "USE_VIPGOLD_BUY", "ALREADY_BUY_SAME_TYPE_DESCRIPTION")
    data = dict(offers=offers, frames=rects, strings={k: strings[k] for k in keys})
    (output / "IslandStoreCatalog.json").write_text(json.dumps(data, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf8")
    print(f"{len(offers)} build-shop offers")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets/regions/island-store")
    args = parser.parse_args()
    build(args.ipa, args.output)
