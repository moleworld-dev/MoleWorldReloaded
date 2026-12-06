"""Extract the original iPad timer caption used during 左左右右."""

import argparse
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture


def generate_counters(archive, output):
    output.mkdir(parents=True, exist_ok=True)
    source = "Payload/MoleWorld.app/zh-Hans.lproj/"
    plist = plistlib.loads(archive.read(source + "buttons_localiPad.plist"))
    sheet = decode_texture(archive.read(source + plist["metadata"]["textureFileName"]))
    atlas_frame(sheet, plist["frames"]["timeLast.png"]).save(output / "WashRoomTimeLast.png")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets" / "washroom")
    args = parser.parse_args()
    with ZipFile(args.ipa) as archive:
        generate_counters(archive, args.output)
