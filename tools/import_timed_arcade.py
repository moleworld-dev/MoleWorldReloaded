"""Extract MiniGameManager's iPad selector, pause and reward sprites from the original IPA."""
import argparse
import json
import plistlib
from pathlib import Path
from zipfile import ZipFile

from PIL import Image

from legacy_textures import atlas_frame, decode_texture

ROOT = Path(__file__).resolve().parents[1]
BUNDLE = "Payload/MoleWorld.app/"


def numbered(prefix, count):
    return [prefix + str(i) for i in range(1, count + 1)]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--out", type=Path, default=ROOT / "assets/ui/arcade")
    args = parser.parse_args()
    sources = {
        "commonui": ["storeitemback_1", "storeitemback_2", "storeitemback_3", "gold", "xp", "menu_back"],
        "buttonsiPad": ["messageboxback"],
        "zh-Hans.lproj/buttons_localiPad": numbered("game_name_", 5) + ["play", "buttonconfirm1", "buttoncontinue1",
            "buttonexit1", "poor", "good", "perfect", "pause1"],
        "miniGameUIiPad": ["mg_outputback", "mg_buttonpause"],
        "cutfruitiPad": numbered("cutfruit", 5) + ["gameprompt_3"],
        "BugiPad": numbered("wormgrade", 4) + ["gameprompt_2"],
        "mineriPad": numbered("oregrade", 4) + numbered("mine_", 9) + ["gameprompt", "goalbanner", "multiply"],
        "plowiPad": numbered("spiling", 4) + ["gamespiling"],
    }
    pictures = {}
    with ZipFile(args.ipa) as z:
        for name, keys in sources.items():
            path = BUNDLE + name + ".plist"
            plist = plistlib.loads(z.read(path))
            texture = decode_texture(z.read(path.rsplit("/", 1)[0] + "/" + plist["metadata"]["textureFileName"]))
            for key in keys:
                pictures[key] = atlas_frame(texture, plist["frames"][key + ".png"])
        for character in ["wensente", "jieke", "anzhuo", "youna"]:
            pictures[character] = decode_texture(z.read(BUNDLE + character + "iPhone-hd.png"))
        digits = decode_texture(z.read(BUNDLE + "font_2iPhone-hd.png"))
        sizes = plistlib.loads(z.read(BUNDLE + "fontiPad.plist"))
        w, h = sizes["font2_width"], sizes["font2_height"]
        for i in range(10):
            pictures["n" + str(i)] = digits.crop((i*w, 0, (i+1)*w, h))
        strings = plistlib.loads(z.read(BUNDLE + "zh-Hans.lproj/Localizable.strings"))
    args.out.mkdir(parents=True, exist_ok=True)
    sheet = Image.new("RGBA", (2048, 2048))
    frames = {}
    x = y = 1
    row = 0
    for key, image in sorted(pictures.items(), key=lambda item: (-item[1].height, item[0])):
        w, h = image.size
        if x + w + 1 > sheet.width:
            x, y, row = 1, y + row + 2, 0
        if y + h >= sheet.height:
            raise ValueError("Timed arcade frames exceed the atlas")
        sheet.paste(image, (x, y))
        frames[key] = [x, y, w, h]
        x += w + 2
        row = max(row, h)
    sheet.crop((0, 0, sheet.width, y + row + 1)).save(args.out / "TimedArcadeAtlas.png")
    output = {"frames": frames, "strings": {k: strings[k] for k in ("REQUIRES_LEVEL", "TOTAL", "POOR_MESSAGE", "GAINS")}}
    (args.out / "TimedArcadeFrames.json").write_text(json.dumps(output, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
