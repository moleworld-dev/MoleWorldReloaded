"""Recover the Spring Poem scores, note sprites, coupons and recordings, plus the surviving Lahm sounds from iOS 5.0.0."""

import argparse
import hashlib
import json
from pathlib import Path
import plistlib
import subprocess
from zipfile import ZipFile

import imageio_ffmpeg
from import_story.table_reader import read_table
from import_farm_audio import decode_wav
from legacy_textures import atlas_frame, decode_texture


FRAMES = {
    "spring_board_big": "SpringPoemBoard",
    "spring_board_rule": "SpringPoemRules",
    "spring_board_music": "SpringPoemMusicAlice",
    "spring_board_music2": "SpringPoemMusicSpring",
    "spring_board_music3": "SpringPoemMusicSky",
    "spring_title_alice": "SpringPoemTitleAlice",
    "spring_title_sky": "SpringPoemTitleSky",
    "spring_title_spring": "SpringPoemTitleSpring",
    "spring_button_rule": "SpringPoemRuleButton",
    "spring_button_off": "SpringPoemRuleClose",
    "spring_button_arrow": "SpringPoemArrow",
    "spring_button_play2": "SpringPoemPlayDisabled",
    "spring_button_give2": "SpringPoemClaimDisabled",
    "sprite_over": "SpringPoemEnded",
    "spring_button_play": "SpringPoemPlay",
    "spring_button_give": "SpringPoemClaim",
    "spring_button_give3": "SpringPoemClaimed",
    "spring_button_arrow2": "SpringPoemArrowOff",
    "spring_button_add": "SpringPoemAdd",
    "spring_button_go": "SpringPoemGo",
    "spring_buff_bling": "SpringPoemGlint",
    "spring_board_give": "SpringPoemPrize",
    **{f"spring_icon_{color}{suffix}": f"SpringPoemNote{i}{state}"
       for i, color in enumerate(("pink", "blue", "yellow"))
       for suffix, state in [("", ""), ("2", "Off")]},
}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1]
    output = root / "assets/ui/spring-poem"
    output.mkdir(parents=True, exist_ok=True)
    prefix = "Payload/MoleWorld.app/"
    with ZipFile(args.ipa) as archive:
        version = plistlib.loads(archive.read(prefix + "Info.plist"))["CFBundleShortVersionString"]
        if version != "5.0.0":
            raise ValueError(f"Expected the 5.0.0 archive, got {version}")
        atlas = plistlib.loads(archive.read(prefix + "SpringPoem.plist"))
        sheet = decode_texture(archive.read(prefix + atlas["metadata"]["textureFileName"]))
        for frame, resource in FRAMES.items():
            atlas_frame(sheet, atlas["frames"][frame + ".png"]).save(output / (resource + ".png"), optimize=True)
        atlas = plistlib.loads(archive.read(prefix + "couponsiPad.plist"))
        sheet = decode_texture(archive.read(prefix + atlas["metadata"]["textureFileName"]))
        coupons = []
        for row in read_table(archive, "zh-Hans.lproj/260_0.dat"):
            key = row["ID"]
            if not 100033 <= int(key) <= 100038:
                continue
            coupons.append([int(key), row["name"], row["description"]])
            frame = hashlib.md5(key.encode()).hexdigest() + ".png"
            atlas_frame(sheet, atlas["frames"][frame]).save(output / f"SpringCoupon{key}.png", optimize=True)
        assert [r[0] for r in coupons] == list(range(100033, 100039))
        (root / "src/MoleWorld.Simulation/Data/SpringCoupons.json").write_text(
            json.dumps(coupons, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
        for chapter in range(3):
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y",
                            "-i", "pipe:0", "-map_metadata", "-1", "-c:a", "libvorbis", "-q:a", "5",
                            str(output / f"SpringPoemTrack{chapter}.ogg")],
                           input=archive.read(prefix + f"musicchapter{chapter}.mp3"), check=True)
        # NaramSpringMainLayer.onActionOperation: plays these by name (0x438be8).
        audio = root / "assets/farm_audio"
        audio.mkdir(parents=True, exist_ok=True)
        for clip, key in [("watering", "LahmWater"), ("catchworm", "LahmCatchWorm"), ("fertilizer", "LahmFertilize")]:
            decode_wav(archive.read(prefix + clip + ".mp3"), audio / (key + ".wav"))
    print(f"Extracted {len(FRAMES)} Spring Poem frames, six coupons, three chapter recordings and three Lahm sounds")
