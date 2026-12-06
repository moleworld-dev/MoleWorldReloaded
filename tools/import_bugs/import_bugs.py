"""Extract BugGame sprites, kitchen props, and original sound effects."""
import argparse
import json
from pathlib import Path
import plistlib
import subprocess
import sys
import zipfile

import imageio_ffmpeg
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture


def import_game(ipa, output, sheet_name, file_name, sound_ids, game_id, standalone=None):
    output.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(ipa) as archive:
        def read(name):
            return archive.read("Payload/MoleWorld.app/" + name)
        def source_atlas(name):
            data = plistlib.loads(read(name + ".plist"))
            return data["frames"], decode_texture(read(data["metadata"]["textureFileName"]))
        frames, sheet = source_atlas(sheet_name)
        images = {Path(k).stem: atlas_frame(sheet, v) for k, v in frames.items()}
        frames, sheet = source_atlas("miniGameUIiPad")
        for name in ("mg_outputback", "mg_buttonpause", "mg_star_1"):
            images[name] = atlas_frame(sheet, frames[name + ".png"])
        if file_name == "bugs":
            prefix = "zh-Hans.lproj/"
            local = plistlib.loads(read(prefix + "buttons_localiPad.plist"))
            local_sheet = decode_texture(read(prefix + local["metadata"]["textureFileName"]))
            images["timeleft1"] = atlas_frame(local_sheet, local["frames"]["timeleft1.png"])
            digits = decode_texture(read("font_1iPhone-hd.png"))
            metrics = plistlib.loads(read("fontiPad.plist"))
            w, h = metrics["font1_width"], metrics["font1_height"]
            for digit in range(10):
                images[f"timer{digit}"] = digits.crop((digit * w, 0, (digit + 1) * w, h))
        frames, sheet = source_atlas("buttonsiPad")
        atlas_frame(sheet, frames[f"game_icon_{game_id}.png"]).save(output / f"{file_name.title()}GameIcon.png")
        if standalone:
            images["background"] = decode_texture(read(standalone))
        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(read("sound.plist"))}
        for sid in sound_ids:
            dest = output / f"Sound{sid}.wav"
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le", str(dest)],
                           input=read(sounds[sid]), check=True)
    frames = {}
    x = y = 2
    row = 0
    for name, sprite in sorted(images.items(), key=lambda p: (-p[1].height, p[0])):
        if x + sprite.width + 2 > 2048:
            x, y, row = 2, y + row + 4, 0
        frames[name] = (x, y, sprite.width, sprite.height)
        row = max(row, sprite.height)
        x += sprite.width + 4
    if y + row + 2 > 2048:
        raise ValueError("Sheet exceeds the 2048-pixel texture target")
    atlas = Image.new("RGBA", (2048, y + row + 2))
    for name, (x, y, _, _) in frames.items():
        atlas.paste(images[name], (x, y))
    atlas.save(output / (file_name + ".png"))
    (output / (file_name + ".json")).write_text(json.dumps(frames, separators=(",", ":")) + "\n", encoding="utf-8")
    print(f"{file_name}: {len(frames)} sprites, {atlas.width} x {atlas.height}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    import_game(args.ipa, ROOT / "assets" / "bugs", "BugiPad", "bugs", [67, 69, 71, 72, 74, 76, 97, 98, 101], 2)
