"""Extract the iPad manor store's Cocos frames and Simplified Chinese catalogue headings."""

import argparse
import json
from pathlib import Path
import plistlib
from zipfile import ZipFile

from PIL import Image
from import_asprite.import_asprite import decode
from import_story.table_reader import read_plist
from legacy_textures import atlas_frame, decode_texture


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--out", type=Path, default=Path(__file__).resolve().parents[1] / "assets/ui/store")
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=True)
    prefix = "Payload/MoleWorld.app/"
    sheets = {
        "commonui": ["gold", "vipgold", "storeitemback_new", "gamehandle", "arrowdown"],
        "buttonsiPad": ["storeBackBoard", "storeInfoBoard", "storeMenuBoard", "storeRecommendedObjectBoard",
                        "storeObjectInfoBoard", "storeButtonBack", "buttonStoreReturn", "buttonStoreEdit",
                        "buttonStoreVIP", "buttonStoreCamera", "storeMenuType_bg4",
                        *[f"storeTableMask{i}" for i in range(1, 5)], *[f"storeMenuType_{i}" for i in range(1, 17)]],
        "zh-Hans.lproj/buttons_localiPad": ["buttonmainmenu1", "buttonStoreBuyNow", *[f"storeTitle_{i}" for i in range(17)]],
        "ShareUIAddtion": [],
    }
    # The original free shortcut uses a localized frame outside commonui.
    standalone = {
        "commonui": {"storeitemback_2": "StoreLockMask"},
        "zh-Hans.lproj/buttons_localiPad": {"shopitem_8": "StoreFreeShell"},
        "buttonsiPad": {"vipinfoback": "StoreVipCard", "vipinfoback_cover": "StoreVipCover"},
        "ShareUIAddtion": {"title_vip": "StoreVipTitle", "vipinfowing": "StoreVipWing", "vipinfobottom": "StoreVipBottom",
                           "buttonrecharge": "StoreVipRecharge", "title_FreeShells": "StoreFreeTitle"},
    }
    pictures = {}
    offers, labels = [], {}
    with ZipFile(args.ipa) as ipa:
        for sheet, names in sheets.items():
            table = plistlib.loads(ipa.read(prefix + sheet + ".plist"))
            texture = table["metadata"]["textureFileName"]
            data = decode_texture(ipa.read(prefix + str(Path(sheet).with_name(texture)).replace("\\", "/")))
            if sheet == "commonui":
                # NewStyleStoreItemsView.loadResourceItems appends these seven shop items in price order.
                rows = read_plist(ipa, "zh-Hans.lproj/100_0.dat")
                shell_icons = Image.new("RGBA", (4 * 192, 2 * 152))
                for i, row in enumerate(sorted(rows.values(), key=lambda r: float(r["price"]))):
                    item = row["itemid"]
                    picture = atlas_frame(data, table["frames"][f"shopitem_{item}.png"])
                    assert i < 8 and picture.width <= 190 and picture.height <= 150
                    px, py = i % 4 * 192 + 1, i // 4 * 152 + 1
                    shell_icons.paste(picture, (px, py))
                    offers.append(dict(id=item, count=row["count"], frame=[px, py, picture.width, picture.height]))
                    # The offline shop never displays a price or the original cash-only description.
                    labels[f"shell_{item}_name"] = row["name"]
                if [offer["id"] for offer in offers] != list(range(1, 8)):
                    raise ValueError("Expected the seven shell bundles before the free shortcut")
                shell_icons.save(args.out / "StoreShellAtlas.png")
            for name in names:
                pictures[name] = atlas_frame(data, table["frames"][name + ".png"])
            for name, resource in standalone.get(sheet, {}).items():
                atlas_frame(data, table["frames"][name + ".png"]).save(args.out / (resource + ".png"))
        strings = plistlib.loads(ipa.read(prefix + "zh-Hans.lproj/Localizable.strings"))
        names = [""] + [strings[f"STORE_MENU_NAME_{i}"] for i in range(1, 17)] + [strings["FREE_SUPERSHELL_HINT"]]
        # StableAnimation maps "shopitem" and "star" to share3 actions 18 and 19.
        sheet = prefix + "share3_scene_aspriteiPad"
        modules, frames, actions = decode(ipa.read(sheet + ".dat"))
        bitmap = decode_texture(ipa.read(sheet + ".png"))
        clips = actions[18:20]
        used_frames = sorted({key[0] for clip in clips for key in clip})
        used_modules = sorted({part[0] for f in used_frames for part in frames[f]})
        for m in used_modules:
            x, y, w, h = modules[m]
            pictures[f"module{m}"] = bitmap.crop((x, y, x + w, y + h))
    entries = {}
    page = Image.new("RGBA", (2048, 2048))
    x = y = row_height = 1
    for key, image in sorted(pictures.items(), key=lambda item: (-item[1].height, item[0])):
        w, h = image.size
        if x + w + 1 > page.width:
            x = 1
            y += row_height + 2
            row_height = 0
        if y + h + 1 > page.height:
            raise ValueError("iPad store frames exceed the atlas size")
        page.paste(image, (x, y))
        entries[key] = [x, y, w, h]
        x += w + 2
        row_height = max(row_height, h)
    page.crop((0, 0, page.width, y + row_height + 1)).save(args.out / "StoreAtlas.png")
    animation = dict(tickRate=24, modules=[entries.pop(f"module{m}") for m in used_modules], grounds=[[0,0],[0,0]],
                     frames=[[[used_modules.index(m), x, y, flags] for m,x,y,flags in frames[f]] for f in used_frames],
                     actions=[[[used_frames.index(f), ticks, x, y, flags] for f,ticks,x,y,flags in clip] for clip in clips])
    lock_keys = ("REQUIRES_LEVEL", "REQUIRES_VIP_LEVEL", "REQUIRES_LEVEL_CROP", "NO_IDLE_FARMER", "NO_IDLE_FARMER_MESSAGE",
                 "REQUIRES_VIP_LEVEL_SHOP", "NEED_ANOTHER_FARMER", "NEED_ANOTHER_FARMER_MESSAGE", "MERMAID_UNLOCKED_MESSAGE",
                 "ALREADY_BUY_SAME_TYPE", "ALREADY_BUY_SAME_TYPE_DESCRIPTION",
                 "NO_GOLD_TITLE", "NO_GOLD_CONTENT", "NO_VIPGOLD_TITLE", "NO_VIPGOLD_MESSAGE",
                 "NO_REQUIRE_ID", "NO_REQUIRE_MESSAGE", "ALREADY_PLACED", "ALREADY_PLACED_MESSAGE", "ALREADY_PLACED_MESSAGE_STEP",
                 "NEED_NEXT_LEVEL", "REQUIRES_LEVEL_NEXT", "EXCEED_MAX_ROOMS", "EXCEED_MAX_ROOMS_MESSAGE",
                 "NEED_RESTAURANT_LEVEL")
    lock_text = {key: strings[key] for key in lock_keys}
    labels["shell_info"] = "单机免费，点一次领一份，次数不限。"
    labels["shell_free_info"] = "选择想要的数量，随时免费领取。"
    (args.out / "StoreFrameData.json").write_text(json.dumps(dict(frames=entries, names=names, animation=animation, locks=lock_text,
                                                                shells=offers, labels=labels),
                                                             ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
