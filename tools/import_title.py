"""Export the original iPad main-menu sprites and the offline Chinese handbook."""
from pathlib import Path
import plistlib
import argparse
import subprocess
from zipfile import ZipFile

from legacy_textures import atlas_frame, decode_texture

ROOT = Path(__file__).resolve().parents[1]
APP = "Payload/MoleWorld.app/"
FRAMES = {
    "zh-Hans.lproj/uncompressiPhone-hd": {"menuplay": "TitlePlay"},
    "uncompressUIiPhone-hd": {"popmenubutton": "TitleCorner", "pushmenubutton": "TitleCornerOpen",
                              "menuhelp_1": "TitleHelpButton", "menuoption_1": "TitleSettingsButton"},
    "buttonsiPad": {"storeback": "TitleBar"},
    "commonui": {"buttonclose1": "TitleClose", "editmusic1": "TitleMusicOn", "editmusic2": "TitleMusicOff",
                 "editsound1": "TitleSoundOn", "editsound2": "TitleSoundOff",
                 "editEffectButton": "TitleNight", "editEffectOff": "TitleNightOff",
                 "toolsicon": "TitleTools", "notice2": "TitleNoticeBell",
                 "notice_wither1": "TitleWitherOn", "notice_wither2": "TitleWitherOff", "crops_ready2": "TitleMatureOff",
                 "mole_return1": "TitleDispatchOn", "mole_return2": "TitleDispatchOff"},
    "zh-Hans.lproj/buttons_localiPad": {"title_help": "TitleHelpHeading", "title_set": "TitleSettingsHeading", "editmusic": "TitleMusic",
                                        "editsound": "TitleSound", "editEffectTitle": "TitleNightLabel", "notice1": "TitleNotice",
                                        "notice_wither": "TitleWither", "crops_ready": "TitleMature", "mole_return": "TitleDispatch"},
}

def export(ipa, sprites_only=False):
    dest = ROOT / "assets/ui"
    with ZipFile(ipa) as archive:
        for stem, frames in FRAMES.items():
            name = APP + stem
            data = plistlib.loads(archive.read(name + ".plist"))
            sheet = decode_texture(archive.read(name.rpartition("/")[0] + "/" + data["metadata"]["textureFileName"]))
            for key, output in frames.items():
                atlas_frame(sheet, data["frames"][key + ".png"]).save(dest / (output + ".png"), optimize=True)
        if not sprites_only:
            help_doc = archive.read(APP + "zh-Hans.lproj/mole_help.html").decode("gb18030")
            subprocess.run(["node", ROOT / "tools/render_title_help.mjs", dest], input=help_doc.encode("utf8"), check=True)

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa")
    parser.add_argument("--sprites-only", action="store_true")
    args = parser.parse_args()
    export(args.ipa, args.sprites_only)
