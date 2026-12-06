"""Extract the original five CutFruit stages, fruit animations, UI and audio."""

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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets" / "cutfruit")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(args.ipa) as archive:
        app = "Payload/MoleWorld.app/"
        read = lambda name: archive.read(app + name)
        frames = plistlib.loads(read("cutfruitiPad.plist"))["frames"]
        sheet = decode_texture(read("cutfruitiPad.pvr.ccz"))
        sprites = {Path(name).stem: atlas_frame(sheet, info) for name, info in frames.items()}
        sprites["background"] = decode_texture(read("minigamebg_3iPad.png"))
        ui = plistlib.loads(read("miniGameUIiPad.plist"))["frames"]
        ui_sheet = decode_texture(read("miniGameUIiPad.pvr.ccz"))
        for name in ("mg_buttonpause", "mg_outputback", "mg_star_1"):
            sprites[name] = atlas_frame(ui_sheet, ui[name + ".png"])
        local_ui = plistlib.loads(read("zh-Hans.lproj/buttons_localiPad.plist"))
        local_sheet = decode_texture(read("zh-Hans.lproj/" + local_ui["metadata"]["textureFileName"]))
        sprites["timeleft"] = atlas_frame(local_sheet, local_ui["frames"]["timeleft1.png"])
        chars = decode_texture(read("font_1iPhone-hd.png"))
        metrics = plistlib.loads(read("fontiPad.plist"))
        w, h = int(metrics["font1_width"]), int(metrics["font1_height"])
        for i in range(10):
            x, y = (i % (chars.width // w)) * w, (i // (chars.width // w)) * h
            sprites[f"digit{i}"] = chars.crop((x, y, x + w, y + h))
        for i in range(1, 6):
            sprites[f"streak{i}"] = decode_texture(read(f"streak{i}iPad.png"))
        local = plistlib.loads(read("zh-Hans.lproj/Localizable.strings"))
        names = [local[f"MINIGAME_FRUIT_LEVEL_NAME_{i}"] for i in range(1, 6)]
        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(read("sound.plist"))}
        for sid in (*range(45, 56), 64, 65):
            music = sid == 45
            codec = ["-c:a", "libvorbis", "-q:a", "5"] if music else ["-c:a", "pcm_s16le"]
            target = args.output / (f"FruitSound{sid}" + (".ogg" if music else ".wav"))
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", *codec, str(target)],
                           input=read(sounds[sid]), check=True)
    position = {}
    x = y = 2
    row = 0
    for key, pic in sorted(sprites.items(), key=lambda p: (-p[1].height, p[0])):
        if x + pic.width + 2 > 2048:
            x, y, row = 2, y + row + 4, 0
        position[key] = [x, y, pic.width, pic.height]
        row = max(row, pic.height)
        x += pic.width + 4
    atlas = Image.new("RGBA", (2048, y + row + 2))
    for key, (x, y, _, _) in position.items():
        atlas.paste(sprites[key], (x, y))
    atlas.save(args.output / "cutfruit.png")
    (args.output / "cutfruit.json").write_text(json.dumps({"frames": position, "levels": names},
        separators=(",", ":"), ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"{len(position)} sprites in {atlas.width} x {atlas.height}; {len(names)} original stages")


if __name__ == "__main__":
    main()
