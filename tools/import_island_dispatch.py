"""Extract NewSceneQuestLayer's iPad numeral sheet and localized strings."""
import plistlib
import sys
from pathlib import Path
from zipfile import ZipFile

from wind_strings import write_strings

from legacy_textures import decode_texture


def export(ipa):
    output = Path(__file__).resolve().parents[1] / "assets/regions/island-dispatch"
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        root = "Payload/MoleWorld.app/"
        image = decode_texture(archive.read(root + "font_1iPhone-hd.png"))
        image.save(output / "IslandDispatchDigits.png")
        source = plistlib.loads(archive.read(root + "zh-Hans.lproj/Localizable.strings"))
        keys = ["MISSION_COMPLETE", "TIME_LEFT", "USE_VIPGOLD_CONTENT", "NOT_ENOUGH_MOLE_MESSAGE", "MOLE_SHORTAGE_HINT", "NO_VIPGOLD_CONTENT"]
        write_strings(output / "IslandDispatchStrings.txt", {key: source[key] for key in keys})


if __name__ == "__main__":
    export(sys.argv[1])
