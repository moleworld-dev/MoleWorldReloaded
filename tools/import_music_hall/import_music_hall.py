"""Export MusicHallLayer's four records, iPad art and original default background music."""
import argparse
import json
from pathlib import Path, PurePosixPath
import plistlib
import subprocess
import sys
from zipfile import ZipFile

import imageio_ffmpeg

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from import_story.table_reader import APP_ROOT, read_table
from legacy_textures import atlas_frame, decode_texture
from wind_strings import write_strings


def generate(ipa, root):
    output = root / "assets/music_hall"
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        rows = read_table(archive, "zh-Hans.lproj/116_0.dat")
        sounds = {int(r["ID"]): r["Name"] for r in plistlib.loads(archive.read(APP_ROOT + "sound.plist"))}
        tracks = []
        clips = {}
        for row in rows:
            source = row["profile_name"]
            key = "ManorTheme" if source == "BGM_001.mp3" else "MusicHall_" + Path(source).stem
            tracks.append(dict(id=int(row["ID"]), name=row["name"], level=int(row["level"]),
                               coins=int(row.get("cost_gold", 0)), shells=int(row.get("cost_vip_gold", 0)), asset=key))
            if key != "ManorTheme":
                clips[key] = source
        for sound_id in (134, 136, 196, 206):
            clips["VillageBgm" + str(sound_id)] = sounds[sound_id]
        # isBgMusic: routes these FX files through the background-music channel.
        for sound_id in (198, 207):
            clips["ManorAmbience" + str(sound_id)] = sounds[sound_id]
        for name, source in clips.items():
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", "-fflags", "+bitexact",
                            "-flags:a", "+bitexact", "-c:a", "libvorbis", "-q:a", "5",
                            str(output / (name + ".ogg"))], input=archive.read(APP_ROOT + source), check=True)
        for sheet, source, dest in [("commonui", "musicdisk", "MusicHallDisc"),
                                    ("zh-Hans.lproj/buttons_localiPad", "title_music", "MusicHallTitle")]:
            table = plistlib.loads(archive.read(APP_ROOT + sheet + ".plist"))
            texture = PurePosixPath(sheet).parent / table["metadata"]["textureFileName"]
            art = decode_texture(archive.read(APP_ROOT + str(texture)))
            atlas_frame(art, table["frames"][source + ".png"]).save(output / (dest + ".png"))
        strings = plistlib.loads(archive.read(APP_ROOT + "zh-Hans.lproj/Localizable.strings"))
        messages = {k: strings[k] for k in ("USE_GOLD_BUY_MUSIC", "USE_VIPGOLD_BUY_MUSIC",
                                            "NO_GOLD_CONTENT", "NO_VIPGOLD_CONTENT")}
        write_strings(output / "MusicHallMessages.txt", messages)
        (root / "src/MoleWorld.Simulation/Data/MusicHall.json").write_text(
            json.dumps(tracks, ensure_ascii=False, indent=2) + "\n", encoding="utf8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--root", type=Path, default=ROOT)
    args = parser.parse_args()
    generate(args.ipa, args.root)
