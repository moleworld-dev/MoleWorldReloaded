"""Export the original game HUD art and background music used by the manor client."""
import argparse
import io
import plistlib
import subprocess
from pathlib import Path
from zipfile import ZipFile

import imageio_ffmpeg
from PIL import Image

from legacy_textures import atlas_frame, decode_texture

ROOT = Path(__file__).resolve().parents[1]
PREFIX = "Payload/MoleWorld.app/"
FRAMES = {
    "commonui": {
        "moleicon": "HudMole", "gold": "HudGold", "item_fruit": "HudFruit",
        "item_flower": "HudFlower", "mail": "HudJournal", "playmusic": "HudMusic",
        "crops_ready1": "CropReady", "xpicon": "HudExperience",
        "finishalarm": "ProductionFlag", "game_affect_7": "LumberOutput",
        "game_affect_8": "MineOutput", "game_affect_10": "RanchOutput",
    },
    "questuiiPad": {"npcdialogback": "DialogBack", "pawprint": "DialogPaw"},
    "buttonsiPad": {"game_icon_1": "FruitGameIcon", "game_icon_5": "FishingGameIcon"},
}

# UserInfoLayer.init (0x53a38), VillageMenuLayer.init (0x5d468) and offline shortcuts.
HUD_FRAMES = {
    "buttonsiPad": {"userinfoback": "HudUserBoard", "userinfoback_1": "HudWorkerBoard",
                    "workerinfo": "HudMessagePaper", "editconfirm1": "HudEditDone"},
    "commonui": {"vipgold": "HudShell", "userinfopb": "HudXpTrack", "seek": "HudLocate",
                 "npcalarm": "HudQuest", "musiclock": "HudMusicOff",
                 "multipleXPIcon": "HudMultiplierXp", "mutipleGoldIcon": "HudMultiplierGold"},
    "zh-Hans.lproj/buttons_localiPad": {"buttonfriend1": "HudFriends", "buttonbuild1": "HudBuild",
                                        "buttonmainmenu1": "HudMenu", "buttonedit1": "HudEdit",
                                        "userinfoback_words": "HudWorkers"},
}

IPAD_FRAMES = {
    "buttonsiPad": {"storeback": "IpadStoreBack", "storebottom_1": "IpadStoreBottomStrip"},
    "commonui": {"buttonclose1": "IpadButtonClose", "like": "ProfileLike", "gq": "ProfileSelected",
                 "alter": "ProfileEdit"},
    "zh-Hans.lproj/buttons_localiPad": {"nickname": "ProfileNickname"},
    "ShareUIAddtion": {f"icon_mask_v{i}": f"ProfileRank{i}" for i in (1, 2, 3)},
}


def export_frames(source, out, mapping):
    out.mkdir(parents=True, exist_ok=True)
    for atlas, entries in mapping.items():
        base = PREFIX + atlas
        plist = plistlib.loads(source.read(base + ".plist"))
        sheet = decode_texture(source.read(base.rsplit("/", 1)[0] + "/" + plist["metadata"]["textureFileName"]))
        for key, name in entries.items():
            atlas_frame(sheet, plist["frames"][key + ".png"]).save(out / (name + ".png"))


def export_hud(source, out):
    export_frames(source, out, HUD_FRAMES)
    export_frames(source, out / "native", IPAD_FRAMES)
    for original, name in [("numbermap.png", "HudNumbers"), ("progressbar1iPad.png", "HudXpFill")]:
        decode_texture(source.read(PREFIX + original)).save(out / (name + ".png"))


def export_app_icon_source(source):
    with Image.open(io.BytesIO(source.read(PREFIX + "iTunesArtwork"))) as artwork:
        # WindEngine requires a square PNG master of at least 1024 pixels.
        master = artwork.convert("RGB").resize((1024, 1024), Image.Resampling.LANCZOS)
        master.save(ROOT / "assets" / "AppIcon.png")


def export(ipa):
    out = ROOT / "assets" / "ui"
    out.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as source:
        export_hud(source, out)
        export_app_icon_source(source)
        for atlas, entries in FRAMES.items():
            plist = plistlib.loads(source.read(PREFIX + atlas + ".plist"))
            sheet = decode_texture(source.read(PREFIX + plist["metadata"]["textureFileName"]))
            for key, name in entries.items():
                atlas_frame(sheet, plist["frames"][key + ".png"]).save(out / (name + ".png"))
        decode_texture(source.read(PREFIX + "logoiPad.png")).save(out / "TitleScreen.png")
        for src, name in [("BGM_001.mp3", "ManorTheme")]:
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error",
                            "-y", "-i", "pipe:0", "-c:a", "libvorbis", "-q:a", "5",
                            str(out / (name + ".ogg"))], input=source.read(PREFIX + src), check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    export(parser.parse_args().ipa)
