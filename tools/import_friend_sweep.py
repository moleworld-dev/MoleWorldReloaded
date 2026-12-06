"""Recover the iPad house-cleaning and animal-care flags, action frames and sounds."""
import argparse
from pathlib import Path
import plistlib
import subprocess
from zipfile import ZipFile

import imageio_ffmpeg
from PIL import Image

from legacy_textures import atlas_frame, decode_texture


ROOT = Path(__file__).resolve().parents[1]
APP = "Payload/MoleWorld.app/"


def save_strip(atlas, entries, frame_names, frame_size, path):
    width, height = frame_size
    strip = Image.new("RGBA", (width * len(frame_names), height))
    for index, name in enumerate(frame_names):
        # CCAnimate replaces the parent's display frame at a shared bottom-center anchor.
        frame = atlas_frame(atlas, entries[name])
        if frame.size != frame_size:
            raise ValueError(f"Unexpected iPad frame {name}: {frame.size}")
        strip.paste(frame, (index * width, 0))
    strip.save(path, optimize=True)


def export(ipa, output):
    folder = output / "ui" / "friend-sweep"
    sounds = output / "farm_audio"
    folder.mkdir(parents=True, exist_ok=True)
    sounds.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        desc = plistlib.loads(archive.read(APP + "commonui.plist"))
        atlas = decode_texture(archive.read(APP + desc["metadata"]["textureFileName"]))
        entries = desc["frames"]
        atlas_frame(atlas, entries["icon_broom.png"]).save(folder / "FriendSweepIcon.png", optimize=True)
        atlas_frame(atlas, entries["soap.png"]).save(folder / "FriendSoapIcon.png", optimize=True)
        save_strip(atlas, entries, [f"broom{i}.png" for i in range(1, 9)], (157, 125),
                   folder / "FriendSweepFrames.png")
        save_strip(atlas, entries, [f"soap{i:02}.png" for i in range(1, 6)], (80, 57),
                   folder / "FriendSoapFrames.png")
        table = {int(row["ID"]): row["Name"] for row in plistlib.loads(archive.read(APP + "sound.plist"))}
        for sound_id, filename in [(104, "FriendSweepSound.wav"), (105, "FriendAnimalCareSound.wav")]:
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le",
                            str(sounds / filename)], check=True, input=archive.read(APP + table[sound_id]))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets")
    args = parser.parse_args()
    export(args.ipa, args.output)
