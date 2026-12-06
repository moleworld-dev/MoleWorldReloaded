"""Export the iPad estate weather and resident decoration emitters.

Run with tools/requirements.txt installed, then regenerate assets/main.pack.json
with tools/build_manifest.py. In iOS 5.5.0, TMSnowLayer.addFromPlistFile
(0x1DF630) loads snow.plist and snowBig.plist; onEnter (0x1DF9AC) draws them
at z=10 and z=11 respectively. Keep the source definitions intact here.
WinterSnow applies the game's post-load iPad overrides. The offline season
uses continuous normal snow whenever the player enters either winter estate.
"""
import argparse
import plistlib
from pathlib import Path
from zipfile import ZipFile

from legacy_textures import decode_texture


def export(ipa, output):
    output.mkdir(parents=True, exist_ok=True)
    prefix = "Payload/MoleWorld.app/"
    with ZipFile(ipa) as archive:
        textures = set()
        for name in ("snow", "snowBig", "pugongying", "bubble", "flogeffect", "smokeBarbecueEffect"):
            definition = plistlib.loads(archive.read(prefix + name + ".plist"))
            textures.add(definition["textureFileName"])
            (output / (name + ".plist")).write_bytes(plistlib.dumps(definition, sort_keys=False))
        for name in sorted(textures):
            decode_texture(archive.read(prefix + name)).save(output / name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().parents[1] / "assets/particles")
    args = parser.parse_args()
    export(args.ipa, args.output)
