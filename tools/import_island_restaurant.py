"""Extract the iPad RestaurantView art, level frames and Simplified Chinese text."""
import hashlib
import json
import plistlib
import sys
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from PIL import Image
from legacy_textures import atlas_frame, decode_texture


def export(ipa):
    root = PurePosixPath("Payload/MoleWorld.app")
    out = Path(__file__).resolve().parents[1] / "assets/regions/island-restaurant"
    out.mkdir(exist_ok=True, parents=True)
    atlas, frames = Image.new("RGBA", (1024, 1024)), {}
    levels = {f"house{i}": hashlib.md5(("30002" if i == 1 else f"30002_{i}").encode("ascii")).hexdigest()
              for i in range(1, 7)}
    x = y = row = 0
    with ZipFile(ipa) as archive:
        for name, entries in [("hv_store1iPad", levels),
                              ("hv_ui1iPad", {k: k for k in ("lv5","lv6","word_frame2","hammer")})]:
            table = plistlib.loads(archive.read(str(root / (name + ".plist"))))
            sheet = decode_texture(archive.read(str(root / table["metadata"]["textureFileName"])))
            for key, frame in entries.items():
                im = atlas_frame(sheet, table["frames"][frame + ".png"])
                if x + im.width > atlas.width:
                    x, y, row = 0, y + row + 1, 0
                atlas.paste(im, (x, y))
                frames[key] = [x, y, im.width, im.height]
                x += im.width + 1
                row = max(row, im.height)
        strings = plistlib.loads(archive.read(str(root / "zh-Hans.lproj/Localizable.strings")))
    keys = ("INFOLABEL_NO_UPGRADE_RESTRA", "INFOLABEL_UPGRADE_RESTRA", "INFOLABEL_MAXLEVEL_RESTRA",
            "INFOLABEL_UPGRAD_SHOP", "USE_GOLD_UPGRADE_RESTAURANT", "NO_GOLD_CONTENT", "NO_VIPGOLD_CONTENT",
            "USE_VIPGOLD_CONTENT", "TIME_LEFT")
    if y + row > atlas.height:
        raise ValueError("Restaurant atlas overflow")
    atlas.crop((0,0,atlas.width,y+row)).save(out / "IslandRestaurantAtlas.png")
    (out / "IslandRestaurantArt.json").write_text(json.dumps({
        "frames": frames, "strings": {key: strings[key] for key in keys}
    }, ensure_ascii=False, separators=(",",":"))+"\n", encoding="utf8")


if __name__ == "__main__":
    export(sys.argv[1])
