"""Import the original 左左右右 room, actors, Chinese title and sound bank."""
import argparse
from pathlib import Path
import plistlib
import subprocess
import sys
import zipfile
import imageio_ffmpeg


ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/"tools"/"import_bugs"))
from import_bugs import import_game
from legacy_textures import atlas_frame, decode_texture
from import_washroom_result import generate_result_audio
from import_washroom_counters import generate_counters


def generate(ipa, music_ipa=None):
    out = ROOT/"assets"/"washroom"
    import_game(ipa, out, "hv_miniGameWRiPad","washroom",[151,152,153,154,155],8)
    with zipfile.ZipFile(ipa) as z:
        generate_result_audio(z, out)
        generate_counters(z, out)
        def read(k): return z.read("Payload/MoleWorld.app/"+k)
        p = plistlib.loads(read("zh-Hans.lproj/hv_buttons_localiPad.plist"))
        sheet = decode_texture(read("zh-Hans.lproj/"+p["metadata"]["textureFileName"]))
        atlas_frame(sheet,p["frames"]["game_name_8.png"]).save(out/"WashRoomTitle.png")
        sounds = {int(row["ID"]): row["Name"] for row in plistlib.loads(read("sound.plist"))}
        track = "Payload/MoleWorld.app/" + sounds[148]
        if music_ipa or track in z.namelist():
            with zipfile.ZipFile(music_ipa or ipa) as music:
                subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error",
                                "-y", "-i", "pipe:0", "-map_metadata", "-1", "-fflags", "+bitexact",
                                "-flags:a", "+bitexact", "-c:a", "libvorbis", "-q:a", "5",
                                str(out / "WashRoomTheme.ogg")], input=music.read(track), check=True)
        elif not (out / "WashRoomTheme.ogg").exists():
            raise FileNotFoundError("GAME_801.mp3 requires --music-ipa pointing to iOS 5.0.0, 3.3.0 or 3.2.0")


if __name__ == "__main__":
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("ipa",type=Path)
    p.add_argument("--music-ipa", type=Path)
    args = p.parse_args()
    generate(args.ipa, args.music_ipa)
