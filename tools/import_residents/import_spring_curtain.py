"""Extract Object.addBathcurtain's full-size 16-frame curtain from the iPad common atlas."""
import argparse
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    with ZipFile(args.ipa) as archive:
        root = "Payload/MoleWorld.app/"
        source = plistlib.loads(archive.read(root + "commonui.plist"))
        atlas = decode_texture(archive.read(root + source["metadata"]["textureFileName"]))
        sheet = Image.new("RGBA", (400, 400))
        for index in range(16):
            frame = atlas_frame(atlas, source["frames"][f"yulian{index + 1}.png"])
            assert frame.size == (100, 100)
            sheet.paste(frame, (index % 4 * 100, index // 4 * 100))
    sheet.save(ROOT / "assets/scenery/spring_curtain.png", optimize=True)


if __name__ == "__main__":
    main()
