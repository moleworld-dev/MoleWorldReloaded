"""Extract the original Simplified Chinese iPad level gift board from MoleWorld.ipa."""
import argparse
import plistlib
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from legacy_textures import atlas_frame, decode_texture


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    target = Path(__file__).resolve().parents[1] / "assets/ui/level-gifts"
    target.mkdir(parents=True, exist_ok=True)
    sheets = {
        "forecastiPad": {"action_level_back": "LevelGiftBackground"},
        "ActivityCenter": {"action_level_title": "LevelGiftTitle", "action_level_perback": "LevelGiftCard"},
        "zh-Hans.lproj/buttons_localiPad": {
            "action_level_take_done": "LevelGiftDone", "action_level_take_ready": "LevelGiftTake",
            **{f"action_level_{n}": f"LevelGiftTier{n}" for n in range(5, 41, 5)}
        },
    }
    with ZipFile(args.ipa) as ipa:
        for name, frames in sheets.items():
            path = PurePosixPath("Payload/MoleWorld.app", name + ".plist")
            data = plistlib.loads(ipa.read(str(path)))
            sheet = decode_texture(ipa.read(str(path.parent / data["metadata"]["textureFileName"])))
            for frame, resource in frames.items():
                atlas_frame(sheet, data["frames"][frame + ".png"]).save(target / (resource + ".png"), optimize=True)


if __name__ == "__main__":
    main()
