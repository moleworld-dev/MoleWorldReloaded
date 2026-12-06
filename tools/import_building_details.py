"""Export the simplified Chinese iPad BuildingView buttons and live population labels."""
import argparse
import plistlib
import subprocess

import imageio_ffmpeg
from pathlib import Path
from zipfile import ZipFile

from wind_strings import write_strings

from legacy_textures import atlas_frame, decode_texture


def export(ipa):
    destination = Path(__file__).resolve().parents[1] / "assets/ui/buildings"
    destination.mkdir(parents=True, exist_ok=True)
    prefix = "Payload/MoleWorld.app/zh-Hans.lproj/"
    buttons = {
        "buttonupgradebuilding1": "Upgrade", "buttonuprebuild1": "Remodel",
        "resetBGM": "MusicReset", "changeBGM": "MusicChange",
        "warehousebutton": "Warehouse", "reclaimbutton": "Reclaim", "reclaimbutton_1": "OscarReclaim",
        "junkshop_sale": "Sale", "junkshop_selectall": "SelectAll",
    }
    with ZipFile(ipa) as archive:
        atlas = plistlib.loads(archive.read(prefix + "buttons_localiPad.plist"))
        sheet = decode_texture(archive.read(prefix + atlas["metadata"]["textureFileName"]))
        for source, label in buttons.items():
            atlas_frame(sheet, atlas["frames"][source + ".png"]).save(destination / f"Building{label}.png")
        archive_root = "Payload/MoleWorld.app/"
        atlas = plistlib.loads(archive.read(archive_root + "ShareUIAddtion.plist"))
        sheet = decode_texture(archive.read(archive_root + atlas["metadata"]["textureFileName"]))
        for key, name in {"minus": "Minus", "add": "Add", "oscar": "Oscar", "numberback": "Number",
                          "titleback": "Header", "right": "Check", "rightback": "CheckBox"}.items():
            atlas_frame(sheet, atlas["frames"]["junkshop_" + key + ".png"]).save(destination / f"Building{name}.png")
        files = {name.rsplit("/", 1)[-1]: name for name in archive.namelist()}
        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(archive.read(files["sound.plist"]))}
        for key in (33, 58):
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-hide_banner", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-c:a", "pcm_s16le", str(destination / f"BuildingSound{key}.wav")],
                           input=archive.read(files[sounds[key]]), check=True)
        strings = plistlib.loads(archive.read(prefix + "Localizable.strings"))
        labels = {key: strings[key] for key in ("ALLWORKER", "DORKER_BY_ROOM", "JUNK_SHOP_TOTALPRICE",
                  "OSCAR_NORMAL_TIPS", "NO_STORAGE_FOR_JUNK", "NO_JUNK_IN_STORAGE")}
        write_strings(destination / "BuildingPopulation.txt", labels)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    export(parser.parse_args().ipa)
