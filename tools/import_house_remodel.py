"""Extract the iPad housing remodel title and messages from the original app."""
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

from wind_strings import write_strings

from legacy_textures import atlas_frame, decode_texture


def export(archive):
    output = Path(__file__).resolve().parents[1] / "assets/ui/housing"
    output.mkdir(parents=True, exist_ok=True)
    locale = "Payload/MoleWorld.app/zh-Hans.lproj/"
    with ZipFile(archive) as ipa:
        table = plistlib.loads(ipa.read(locale + "buttons_localiPad.plist"))
        sheet = decode_texture(ipa.read(locale + table["metadata"]["textureFileName"]))
        atlas_frame(sheet, table["frames"]["title_rebuild.png"]).save(output / "HousingRebuild.png")
        messages = plistlib.loads(ipa.read(locale + "Localizable.strings"))
        keys = ("USE_VIPGOLD_BUY", "VIP_TO_COMMON_HOUSE_TIP", "NO_GOLD_CONTENT", "NO_VIPGOLD_CONTENT",
                "NO_UPGRADE_ROOM", "USE_VIPGOLD_UPGRADE")
        write_strings(output / "HousingMessages.txt", {key: messages[key] for key in keys})


if __name__ == "__main__":
    export(sys.argv[1])
