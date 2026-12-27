"""Import iPad game-room buttons and localised titles used by BuildingView."""
import argparse
import plistlib
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from wind_strings import write_strings

from legacy_textures import atlas_frame, decode_texture


def export(ipa):
    root = PurePosixPath("Payload/MoleWorld.app")
    dest = Path(__file__).resolve().parents[1] / "assets/ui/arcade_rooms"
    dest.mkdir(parents=True, exist_ok=True)
    sources = {
        "buttonsiPad": {"menuback_1": "Ready"},
        "zh-Hans.lproj/buttons_localiPad": {
            "playgamepractice1": "Practice", "playgamereward1": "Reward",
            **{f"game_name_{i}": f"Title{i}" for i in range(1, 6)},
        },
    }
    with ZipFile(ipa) as archive:
        for atlas, frames in sources.items():
            path = root / atlas
            plist = plistlib.loads(archive.read(str(path.with_suffix(".plist"))))
            sheet = decode_texture(archive.read(str(path.parent / plist["metadata"]["textureFileName"])))
            for key, title in frames.items():
                atlas_frame(sheet, plist["frames"][key + ".png"]).save(dest / f"ArcadeRoom{title}.png")
        strings = plistlib.loads(archive.read(str(root / "zh-Hans.lproj/Localizable.strings")))
        write_strings(dest / "ArcadeRoomStrings.txt", {k: strings[k] for k in
            ("USE_VIPGOLD_GAME", "CANT_INSTANT_CLEAN_MESSAGE", "NO_VIPGOLD_MESSAGE", "TIME_LEFT")})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    export(parser.parse_args().ipa)
