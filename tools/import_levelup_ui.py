"""Extract the main estate's iPad level-up backdrop and five celebration frames."""
import argparse
import plistlib
from pathlib import Path
from zipfile import ZipFile

from legacy_textures import atlas_frame, decode_texture

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("ipa", type=Path)
args = parser.parse_args()
target = Path(__file__).resolve().parents[1] / "assets/ui/levelup"
target.mkdir(parents=True, exist_ok=True)
root = "Payload/MoleWorld.app/"
with ZipFile(args.ipa) as ipa:
    (target / "LevelUpBackground.png").write_bytes(ipa.read(root + "levelupbkgiPhone-hd.png"))
    atlas = plistlib.loads(ipa.read(root + "commonui.plist"))["frames"]
    sheet = decode_texture(ipa.read(root + "commonui.pvr.ccz"))
    for i in range(1, 6):
        atlas_frame(sheet, atlas[f"flower_{i}.png"]).save(target / f"LevelUpFlower{i}.png", optimize=True)
