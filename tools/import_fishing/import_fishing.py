"""Build the original iPad fishing stage and its animated sprite atlas."""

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


def read_images(archive):
    app = "Payload/MoleWorld.app/"
    sheet = decode_texture(archive.read(app + "fishiPad.pvr.ccz"))
    frames = plistlib.loads(archive.read(app + "fishiPad.plist"))["frames"]
    sprites = {}
    for name, entry in frames.items():
        stem = Path(name).stem
        if (stem.startswith(("fish", "kg_", "flash", "sun_")) or stem in ("gameprompt", "goalbanner")):
            sprites[stem] = atlas_frame(sheet, entry)
    def sheet_frames(key, names):
        table = plistlib.loads(archive.read(app + key + ".plist"))
        texture = table["metadata"]["textureFileName"]
        source = decode_texture(archive.read(app + str(Path(key).parent / texture).replace("\\", "/")))
        for name in names:
            sprites[name] = atlas_frame(source, table["frames"][name + ".png"])

    sheet_frames("miniGameUIiPad", ["mg_buttonpause", "mg_star_1"])
    sheet_frames("commonui", ["menu_back"])
    sheet_frames("buttonsiPad", ["messageboxback"])
    sheet_frames("zh-Hans.lproj/buttons_localiPad",
                 ["play", "buttoncontinue1", "buttonexit1", "pause1"] +
                 [f"fisherman_{i}" for i in range(1, 6)])
    for name in ("gameprompt_2", "gameprompt_3", "multiply", "bubble"):
        sprites[name] = atlas_frame(sheet, frames[name + ".png"])
    sprites["background"] = decode_texture(archive.read(app + "fishbgiPad.png"))
    sprites["finale-bubble"] = decode_texture(archive.read(app + "bubble.png"))
    for index in range(1, 4):
        sprites[f"wave_{index}"] = decode_texture(archive.read(app + f"wave_{index}_ipad.png"))
    sprites["ch_mole"] = decode_texture(archive.read(app + "moleiPhone-hd.png"))
    metrics = plistlib.loads(archive.read(app + "fontiPad.plist"))
    for variant, dimensions in ((1, 1), (2, 2), (4, 1)):
        texture = decode_texture(archive.read(app + f"font_{variant}iPhone-hd.png"))
        width, height = (int(metrics[f"font{dimensions}_{axis}"]) for axis in ("width", "height"))
        for digit in range(10):
            x = digit % (texture.width // width) * width
            y = digit // (texture.width // width) * height
            sprites[f"d{variant}_{digit}"] = texture.crop((x, y, x + width, y + height))
    return sprites



def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets" / "fishing")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(args.ipa) as archive:
        sprites = read_images(archive)
        app = "Payload/MoleWorld.app/"
        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(archive.read(app + "sound.plist"))}
        for number, name in ((77, "FishingMusic"), (78, "FishingCatch"), (79, "FishingHit"),
                             (80, "FishingLose"), (81, "FishingGold")):
            codec = ["-c:a", "libvorbis", "-q:a", "5"] if number == 77 else ["-c:a", "pcm_s16le"]
            target = args.output / (name + (".ogg" if number == 77 else ".wav"))
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", *codec, str(target)],
                           input=archive.read(app + sounds[number]), check=True)
    width = 2048
    x = y = row = 2
    frames = {}
    for name, image in sorted(sprites.items(), key=lambda p: -p[1].height):
        if x + image.width + 2 > width:
            x, y, row = 2, y + row + 4, 0
        frames[name] = (x, y, image.width, image.height)
        row = max(row, image.height)
        x += image.width + 4
    atlas = Image.new("RGBA", (width, y + row + 2))
    for name, (x, y, _, _) in frames.items():
        atlas.paste(sprites[name], (x, y))
    atlas.save(args.output / "fishing.png")
    (args.output / "fishing.json").write_text(
        json.dumps(frames, separators=(",", ":")) + "\n", encoding="utf-8")
    print(f"{len(frames)} fishing sprites in {atlas.width} x {atlas.height}")


if __name__ == "__main__":
    main()


