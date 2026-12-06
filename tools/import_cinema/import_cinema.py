"""Extract the outdoor cinema's iPad screen, projector frames, and original touch sound."""
import argparse
import hashlib
from pathlib import Path
import plistlib
import subprocess
import sys
from zipfile import ZipFile

import imageio_ffmpeg
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from legacy_textures import atlas_frame, decode_texture


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    output = ROOT / "assets/ui/cinema"
    output.mkdir(parents=True, exist_ok=True)
    base = "Payload/MoleWorld.app/"
    with ZipFile(args.ipa) as archive:
        atlas = plistlib.loads(archive.read(base + "store1iPad.plist"))
        sheet = decode_texture(archive.read(base + atlas["metadata"]["textureFileName"]))
        # addAnimation uses 1–2; changeMovie uses 3–7 and wraps to 3.
        strip = Image.new("RGBA", (108 * 7, 116))
        for index in range(1, 8):
            key = hashlib.md5(f"14146_{index}".encode()).hexdigest() + ".png"
            frame = atlas_frame(sheet, atlas["frames"][key])
            assert frame.size == ((98, 97) if index <= 2 else (108, 116))
            strip.paste(frame, ((index - 1) * 108, 0))
        strip.save(output / "CinemaReels.png", optimize=True)
        sound = archive.read(base + "SOUND_018.mp3")
    subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-v", "error", "-y", "-i", "pipe:0",
                    "-vn", "-c:a", "pcm_s16le", str(output / "CinemaProjector.wav")], input=sound, check=True)


if __name__ == "__main__":
    main()
