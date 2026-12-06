"""Export the iPad transformation sprites and the sounds invoked by EatCandyTask."""
import argparse
import json
from pathlib import Path
import plistlib
import subprocess
from tempfile import TemporaryDirectory
from zipfile import ZipFile

import imageio_ffmpeg
from PIL import Image
from import_scenery.import_scenery import ROOT, Sources, compact_sheet, write_json
from legacy_textures import atlas_frame


def export_worker_alarm(source, output):
    # Both HourGlass constructors look up the same 24px face. Its rotating
    # child must retain the full frame even though the dial hand is trimmed.
    table = plistlib.loads(source.read("commonui.plist"))
    sheet = source.sheet(table["metadata"]["textureFileName"])
    for frame, asset in (("workeralarm1.png", "WorkerAlarmFace"), ("workeralarm2.png", "WorkerAlarmHand")):
        picture = atlas_frame(sheet, table["frames"][frame])
        assert picture.size == (24, 24)
        picture.save(output / (asset + ".png"), optimize=True)


def export(ipa, output):
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive, TemporaryDirectory() as folder:
        source = Sources(archive)
        temp = Path(folder)
        data = dict(tickRate=24, modules=[], frames=[], actions=[], grounds=[])
        images = []
        width = 0
        # Stable lookup uses the actor's string ID or the named effect. Preserve
        # those action offsets even though the two DATs number frames separately.
        for keys in (("1301", "yanwu"), ("1303", "1303_2")):
            sheet = source.actions[keys[0]][0]
            bindings = []
            for key in keys:
                name, action = source.actions[key]
                assert name == sheet
                bindings.append((key, action, None))
            compact_sheet(source, sheet, bindings, temp, sheet)
            part = json.loads((temp / (sheet + "Motion.json")).read_text("utf-8"))
            with Image.open(temp / (sheet + ".png")) as pic:
                images.append(pic.copy())
            module_offset = len(data["modules"])
            frame_offset = len(data["frames"])
            data["modules"].extend([[x + width, y, w, h] for x, y, w, h in part["modules"]])
            data["frames"].extend([[[mi + module_offset, *entry] for mi, *entry in frame]
                                   for frame in part["frames"]])
            data["actions"].extend([[[fi + frame_offset, *entry] for fi, *entry in action]
                                    for action in part["actions"]])
            data["grounds"].extend(part["grounds"])
            width += images[-1].width

        atlas = Image.new("RGBA", (width, max(im.height for im in images)))
        left = 0
        for im in images:
            atlas.paste(im, (left, 0))
            left += im.width
        atlas.save(output / "CandyResidentSheet.png", optimize=True)
        write_json(output / "CandyResidentMotion.json", data)
        export_worker_alarm(source, output)

        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(source.read("sound.plist"))}
        for number in (112, 125, 126, 127, 128, 130, 138):
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le",
                            str(output / f"CandyResidentSound{number}.wav")], input=source.read(sounds[number]),
                           check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets/orchard")
    args = parser.parse_args()
    export(args.ipa, args.output)
