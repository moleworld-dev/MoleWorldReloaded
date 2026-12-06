"""Extract the Spring Poem archive panels from the iOS 5.0.0 atlas."""

import argparse
from pathlib import Path
import plistlib
from zipfile import ZipFile

from legacy_textures import atlas_frame, decode_texture


FRAMES = {
    "spring_board_big": "SpringPoemBoard",
    "spring_board_rule": "SpringPoemRules",
    "spring_board_music": "SpringPoemMusicAlice",
    "spring_board_music2": "SpringPoemMusicSky",
    "spring_board_music3": "SpringPoemMusicSpring",
    "spring_title_alice": "SpringPoemTitleAlice",
    "spring_title_sky": "SpringPoemTitleSky",
    "spring_title_spring": "SpringPoemTitleSpring",
    "spring_button_rule": "SpringPoemRuleButton",
    "spring_button_off": "SpringPoemRuleClose",
    "spring_button_arrow": "SpringPoemArrow",
    "spring_button_play2": "SpringPoemPlayDisabled",
    "spring_button_give2": "SpringPoemClaimDisabled",
    "sprite_over": "SpringPoemEnded",
}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    output = Path(__file__).resolve().parents[1] / "assets/ui/spring-poem"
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
    print(f"Extracted {len(FRAMES)} Spring Poem frames")
