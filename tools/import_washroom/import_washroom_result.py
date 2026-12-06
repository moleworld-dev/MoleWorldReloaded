"""Import the three original achievement stamp effects used by 左左右右."""

import argparse
from pathlib import Path
import plistlib
import subprocess
from zipfile import ZipFile

import imageio_ffmpeg


ROOT = Path(__file__).resolve().parents[2]
APP = "Payload/MoleWorld.app/"


def generate_result_audio(archive, output):
    output.mkdir(parents=True, exist_ok=True)
    sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(archive.read(APP + "sound.plist"))}
    for sound_id in (61, 62, 63):
        subprocess.run([
            imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
            "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le",
            str(output / f"WashRoomResultSound{sound_id}.wav"),
        ], input=archive.read(APP + sounds[sound_id]), check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets" / "washroom")
    args = parser.parse_args()
    with ZipFile(args.ipa) as archive:
        generate_result_audio(archive, args.output)
