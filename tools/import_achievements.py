"""Extract the iPad manor achievement window and all 62 original badges."""

import argparse
import json
import plistlib
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from PIL import Image

from legacy_textures import atlas_frame, decode_texture


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--out", type=Path, default=Path(__file__).resolve().parents[1] / "assets/ui/achievements")
    args = parser.parse_args()
    args.out.mkdir(exist_ok=True, parents=True)
    common = ["achievementBackTop", "achievementBackCenter", "achievementBackButtom", "achievement_item",
              "ublockAchievementBack", "achievement_badge_unlocked", "achievementShowBoard", "gold", "xp", "vipgold"]
    sources = {
        "commonui": common + [f"achievement_badge_{i}" for i in range(1, 61)],
        "ShareUIAddtion": ["achievement_badge_61", "achievement_badge_62"],
        "zh-Hans.lproj/buttons_localiPad": ["title_budge", "newMedalTitle"],
    }
    pictures = {}
    with ZipFile(args.ipa) as archive:
        bundle = PurePosixPath("Payload/MoleWorld.app")
        for source, keys in sources.items():
            plist = bundle / (source + ".plist")
            table = plistlib.loads(archive.read(str(plist)))
            sheet = decode_texture(archive.read(str(plist.parent / table["metadata"]["textureFileName"])))
            for name in keys:
                pictures[name] = atlas_frame(sheet, table["frames"][name + ".png"])
        strings = plistlib.loads(archive.read(str(bundle / "zh-Hans.lproj/Localizable.strings")))
    page = Image.new("RGBA", (2048, 2048))
    frames = {}
    x, y, row_height = 1, 1, 0
    for name, frame in sorted(pictures.items(), key=lambda pair: (-pair[1].height, pair[0])):
        w, h = frame.size
        if x + w + 1 > page.width:
            x, y, row_height = 1, y + row_height + 2, 0
        if y + h >= page.height:
            raise ValueError("Achievement frames exceed the atlas")
        page.paste(frame, (x, y))
        frames[name] = [x, y, w, h]
        x += w + 2
        row_height = max(row_height, h)
    page.crop((0, 0, page.width, y + row_height + 1)).save(args.out / "AchievementsAtlas.png")
    metadata = {"reward": strings["ACHIEVEMENT_REWARD"], "frames": frames}
    (args.out / "AchievementsFrames.json").write_text(
        json.dumps(metadata, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
