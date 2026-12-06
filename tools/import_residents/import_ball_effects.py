"""Import the two iPad screen splashes and their shared alpha eraser."""
import argparse
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    output = ROOT / "assets/scenery"
    with ZipFile(args.ipa) as archive:
        base = "Payload/MoleWorld.app/"
        index = plistlib.loads(archive.read(base + "ShareUIAddtion.plist"))
        sheet = decode_texture(archive.read(base + index["metadata"]["textureFileName"]))
        for name in ("snow_ball_effect.png", "water_ball_effect.png"):
            atlas_frame(sheet, index["frames"][name]).save(output / name, optimize=True)
        decode_texture(archive.read(base + "Particle.png")).save(output / "ball_eraser.png", optimize=True)
