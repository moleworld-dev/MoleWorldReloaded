"""Recover the retail MoveLayer, EditMenuLayer and warehouse headings."""
from pathlib import Path, PurePosixPath
import plistlib
import subprocess
import sys
from zipfile import ZipFile

from wind_strings import write_strings
import imageio_ffmpeg

from legacy_textures import atlas_frame, decode_texture


def export(path):
    root = PurePosixPath("Payload/MoleWorld.app")
    out = Path(__file__).resolve().parents[1] / "assets/ui/edit"
    out.mkdir(parents=True, exist_ok=True)
    with ZipFile(path) as ipa:
        for sheet, names in {
            "buttonsiPad": {"buttoneditenable": "On", "buttoneditdisable": "Off", "editconfirm1": "Confirm",
                            "editflip1": "Flip", "editstore1": "Store"},
            "zh-Hans.lproj/buttons_localiPad": {"buttonreturn1": "Back", "title_storage": "Stock",
                                                "title_building_storage": "HouseStock", "buttonupgradebuilding1": "Upgrade"},
        }.items():
            file = root / sheet
            table = plistlib.loads(ipa.read(str(file.with_suffix(".plist"))))
            source = decode_texture(ipa.read(str(file.parent / table["metadata"]["textureFileName"])))
            for key, name in names.items():
                atlas_frame(source, table["frames"][key + ".png"]).save(out / f"Edit{name}.png")
        strings = plistlib.loads(ipa.read(str(root / "zh-Hans.lproj/Localizable.strings")))
        keys = ["MOVE_GOODS_WARNING", "MOVE_HOUSE_WARNING", "ONE_KEY_MOVE_GOODS_WARNING",
                "ONE_KEY_MOVE_HOUSE_WARNING", "NO_STORAGE", "NO_HOUSE_STORAGE", "REMOVE_BUILDING_CONTENT",
                "CANCEL_EXCHANGE_HINT", "CANCEL_ACTIVITY_GIFT_WARNING", "DIVINE_OBJECT_DELETE", "DIVINE_LACK_VIP_GOLD"]
        write_strings(out / "EditStrings.txt", {k: strings[k] for k in keys})
        files = {name.rsplit("/", 1)[-1]: name for name in ipa.namelist()}
        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(ipa.read(files["sound.plist"]))}
        for key in (39, 40):
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le",
                            str(out / f"EditSound{key}.wav")], input=ipa.read(files[sounds[key]]), check=True)


if __name__ == "__main__":
    export(sys.argv[1])
