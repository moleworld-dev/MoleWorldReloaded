"""Recover the 5.5.0 iPad crystal catalogue and exchange centre from MoleWorld.app."""
import argparse
import hashlib
import json
import plistlib
from pathlib import Path
from zipfile import ZipFile

from PIL import Image

from import_story.table_reader import read_table
from legacy_textures import atlas_frame, decode_texture


# Simplified Chinese 260_0.dat, rows 100024 and 100025, from the archive's 4.6.0 and 4.7.0 IPA.
# The pictures are already in the 5.5.0 manor catalogue as the related item IDs.
ARCHIVED_ILLUSTRATIONS = [
    dict(id=100024, name="风之舞", description="参加“筝先恐后”活动可获得", source=3116, version="4.6.0"),
    dict(id=100025, name="艾草", description="在好友家打扫房屋、给宠物洗澡有机会获得。", source=3117, version="4.7.0"),
]


def export(ipa):
    root = Path(__file__).resolve().parents[1]
    dest = root / "assets/ui/coupons"
    dest.mkdir(parents=True, exist_ok=True)
    bundle = "Payload/MoleWorld.app/"
    sheets = {
        "ShareUIAddtion": ("title_exchangeCenter title_exchangeFunction title_illustrations coupon_msgBox "
                           "coupon_msgArrowLeftTop coupon_msgArrowRightTop coupon_msgArrowLeftBottom "
                           "coupon_msgArrowRightBottom button_back_unselected button_back_selected "
                           "table_back_left table_back_lefttop table_back_top table_back_righttop table_back_right coupon_mask").split(),
        "buttonsiPad": ["exchange_row_back", "exchange_element_back", "exchange_arrow"],
        "commonui": ["storeitemback_new"],
    }
    with ZipFile(ipa) as archive:
        coupons = []
        gems = {}
        for r in read_table(archive, "zh-Hans.lproj/260_0.dat"):
            key = r["ID"]
            gems[hashlib.md5(key.encode()).hexdigest()] = key
            coupons.append([int(key), r["name"], r["description"], int(r.get("related_id", 0)),
                            int(r.get("related_type", 0)), round(float(r["posibility"]) * 100)])
        sheets["couponsiPad"] = list(gems)
        frames = {}
        for atlas, keys in sheets.items():
            desc = plistlib.loads(archive.read(bundle + atlas + ".plist"))
            sheet = decode_texture(archive.read(bundle + desc["metadata"]["textureFileName"]))
            for key in keys:
                frames[gems.get(key, key)] = atlas_frame(sheet, desc["frames"][key + ".png"])
        language = plistlib.loads(archive.read(bundle + "zh-Hans.lproj/Localizable.strings"))
    page = Image.new("RGBA", (1024, 2048))
    regions = {}
    x, y, h = 1, 1, 0
    for name, img in sorted(frames.items(), key=lambda v: -v[1].height):
        if x + img.width > page.width:
            x, y, h = 1, y + h + 2, 0
        if y + img.height > page.height:
            raise ValueError("Crystal atlas too large")
        page.paste(img, (x, y))
        regions[name] = [x, y, img.width, img.height]
        x += img.width + 2
        h = max(h, img.height)
    page.crop((0, 0, page.width, y + h + 1)).save(dest / "CouponAtlas.png")
    labels = {s: language[s] for s in ["NOT_ENOUGH_COUPONS", "CONFIRM_TO_EXCHANGE", "ALREADY_PLACED_MESSAGE"]}
    (dest / "CouponFrameData.json").write_text(json.dumps(dict(frames=regions, labels=labels, archived=ARCHIVED_ILLUSTRATIONS),
                                               indent=2, ensure_ascii=False) + "\n", encoding="utf8")
    (root / "src/MoleWorld.Simulation/Data/Coupons.json").write_text(
        json.dumps(coupons, ensure_ascii=False, indent=2) + "\n", encoding="utf8")


if __name__ == "__main__":
    arg = argparse.ArgumentParser(description=__doc__)
    arg.add_argument("ipa", type=Path)
    export(arg.parse_args().ipa)
