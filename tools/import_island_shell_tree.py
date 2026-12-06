"""Extract the Golden Island shell-tree controls, Simplified Chinese labels and touch sound."""
from pathlib import Path, PurePosixPath
import plistlib
import subprocess
import sys
from zipfile import ZipFile

from wind_strings import write_strings

import imageio_ffmpeg
from import_story.table_reader import read_table
from legacy_textures import atlas_frame, decode_texture


def export(ipa):
    bundle = PurePosixPath("Payload/MoleWorld.app")
    out = Path(__file__).resolve().parents[1] / "assets/regions/island-shell-tree"
    out.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        for atlas, frame, key in [
            ("hv_ui1iPad", "growthvalue.png", "ShellTreeGrowth"),
            ("zh-Hans.lproj/hv_buttons_localiPad", "buttonharvest.png", "ShellTreeHarvest"),
        ]:
            table_path = bundle / (atlas + ".plist")
            table = plistlib.loads(archive.read(str(table_path)))
            sheet = decode_texture(archive.read(str(table_path.parent / table["metadata"]["textureFileName"])))
            atlas_frame(sheet, table["frames"][frame]).save(out / (key + ".png"))
        text = plistlib.loads(archive.read(str(bundle / "zh-Hans.lproj/Localizable.strings")))
        tree = next(row for row in read_table(archive, "propertyHV.dat") if int(row["ID"]) == 32015)
        sample = archive.read(str(bundle / (tree["music"] + ".mp3")))
        subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                        "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le",
                        str(out / "ShellTreeTouch.wav")], input=sample, check=True)
    keys = ["SUPER_SHELL_TREE_HINT", "GROWTH_VALUE", "GROWTH_VALUE_NOT_ENOUGH", "MATURE_COUNT_DOWN",
            "TIME_LEFT", "SUPER_SHELL_TREE_EXPIRE"]
    write_strings(out / "ShellTreeText.txt", {key: text[key] for key in keys})


if __name__ == "__main__":
    export(sys.argv[1])
