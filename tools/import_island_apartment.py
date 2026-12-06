"""Import the Holiday Village apartment's iPad controls and Simplified Chinese notices."""
import plistlib
import sys
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from wind_strings import write_strings

from legacy_textures import atlas_frame, decode_texture


def export(ipa):
    out = Path(__file__).resolve().parents[1] / "assets/regions/island-apartment"
    out.mkdir(parents=True, exist_ok=True)
    root = PurePosixPath("Payload/MoleWorld.app")
    with ZipFile(ipa) as archive:
        tables = {
            "hv_ui1iPad": {"mole_small": "Small", "mole_big": "Worker", "mole_frame": "Slot", "button_call": "Call"},
            "zh-Hans.lproj/buttons_localiPad": {"buttonshop1": "Shop"},
        }
        for table_name, frames in tables.items():
            path = root / table_name
            table = plistlib.loads(archive.read(str(path.with_suffix(".plist"))))
            sheet = decode_texture(archive.read(str(path.parent / table["metadata"]["textureFileName"])))
            for source, name in frames.items():
                frame = atlas_frame(sheet, table["frames"][source + ".png"])
                frame.save(out / f"IslandApartment{name}.png")
        strings = plistlib.loads(archive.read(str(root / "zh-Hans.lproj/Localizable.strings")))
        keys = ("TIME_LEFT", "EXCEED_MAX_MOLES", "EXCEED_RESTAURANT_LIMIT", "USE_VIPGOLD_CONTENT", "NO_VIPGOLD_CONTENT")
        write_strings(out / "IslandApartmentText.txt", {key: strings[key] for key in keys})


if __name__ == "__main__":
    export(sys.argv[1])
