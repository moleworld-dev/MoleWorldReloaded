"""Extract the original iPad animal recycler's five sprites."""
import plistlib
import sys
from pathlib import Path
from zipfile import ZipFile

from legacy_textures import atlas_frame, decode_texture


def export(archive):
    target = Path(__file__).resolve().parents[1] / "assets/ui/pet_home"
    target.mkdir(parents=True, exist_ok=True)
    with ZipFile(archive) as ipa:
        root = "Payload/MoleWorld.app/"
        data = plistlib.loads(ipa.read(root + "ShareUIAddtion71.plist"))
        sheet = decode_texture(ipa.read(root + data["metadata"]["textureFileName"]))
        frames = {"pet_board_number": "Count", "pet_button_into": "Store",
                  "pet_button_out": "Release", "pet_picture_1": "Corner", "pet_title_family": "Title"}
        for key, name in frames.items():
            atlas_frame(sheet, data["frames"][key + ".png"]).save(target / f"PetHome{name}.png")


if __name__ == "__main__":
    export(sys.argv[1])
