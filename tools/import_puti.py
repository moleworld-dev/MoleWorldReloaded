"""Extract the three original iPad clips registered for main-village NPC 97."""
import argparse
import json
from pathlib import Path
import plistlib
import subprocess
import sys
from zipfile import ZipFile

import imageio_ffmpeg

ROOT = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(ROOT / "tools"), str(ROOT / "tools/import_manor")]
from import_manor import Sources
from import_scenery.import_scenery import compact_sheet


def export(ipa: Path, output: Path, sounds: Path):
    with ZipFile(ipa) as archive:
        sources = Sources(archive)
        sheet, first = sources.actions["97"]
        assert (sheet, first) == ("npc_asprite", 4)
        output.mkdir(parents=True, exist_ok=True)
        compact_sheet(sources, sheet, [(str(i), first + i, None) for i in range(3)], output, "puti")
        sound_files = {int(entry["ID"]): entry["Name"] for entry in plistlib.loads(sources.read("sound.plist"))}
        sounds.mkdir(parents=True, exist_ok=True)
        for sound_id in (168, 169, 217):
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "pcm_s16le",
                            str(sounds / f"PutiGreeting{sound_id}.wav")], input=sources.read(sound_files[sound_id]), check=True)
    generated = output / "putiMotion.json"
    motion = json.loads(generated.read_text(encoding="utf-8"))
    # Centres of the ground shadows painted into the first frames, in ASprite coordinates.
    motion["grounds"] = [[-2, 57], [-2, 58], [-2, 56]]
    (output / "puti.json").write_text(json.dumps(motion, separators=(",", ":")) + "\n", encoding="utf-8")
    generated.unlink()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets/asprite")
    parser.add_argument("--sounds", type=Path, default=ROOT / "assets/farm_audio")
    args = parser.parse_args()
    export(args.ipa, args.output, args.sounds)
