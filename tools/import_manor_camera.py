"""Extract the iPad manor camera controls, frame borders, and shutter sound from the retail IPA."""
import argparse
import hashlib
import json
from pathlib import Path
import plistlib
import subprocess
from zipfile import ZipFile

import imageio_ffmpeg

from legacy_textures import atlas_frame, decode_texture


ROOT = Path(__file__).resolve().parents[1]
APP = "Payload/MoleWorld.app/"
ATLAS_FRAMES = {
    "commonui": {
        "menu_back.png": "CameraMenuBack",
        "buttoncamera1.png": "CameraShutter",
        "new_shine.png": "CameraFrameShine",
        "photo_back_left.png": "CameraFramePanelLeft",
        "photo_back_right.png": "CameraFramePanelRight",
        "photo_back_top.png": "CameraFramePanelTop",
        "photo_back_bottom.png": "CameraFramePanelBottom",
    },
    "buttonsiPad": {"button_photo_frame.png": "CameraFramesButton"},
    "zh-Hans.lproj/buttons_localiPad": {"buttonreturn1.png": "CameraBack"},
    "zh-Hans.lproj/shareiPhone-hd": {
        f"share_{index}.png": f"CameraResultShare{index}" for index in range(1, 7)
    },
    "scenesShareStore1iPad": {hashlib.md5(b"91000").hexdigest() + ".png": "CameraFrame91000Preview"},
    "ShareUIAddtion": {
        "share_wechat.png": "CameraResultWeChat",
        **{f"{frame_id}_{side}.png": f"CameraFrame{frame_id}{side.title()}"
        for frame_id in range(90000, 90005)
        for side in ("top", "left")}
    },
}


def generate(ipa, output):
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        for atlas, frames in ATLAS_FRAMES.items():
            path = APP + atlas
            plist = plistlib.loads(archive.read(path + ".plist"))
            texture_file = path.rsplit("/", 1)[0] + "/" + plist["metadata"]["textureFileName"]
            texture = decode_texture(archive.read(texture_file))
            for source, resource in frames.items():
                image = atlas_frame(texture, plist["frames"][source])
                image.save(output / (resource + ".png"))
                print(f"{resource} {image.width}x{image.height} <- {atlas}/{source}")

        language = plistlib.loads(archive.read(APP + "zh-Hans.lproj/Localizable.strings"))
        keys = ("CAMERA_PHOTO_TITLE", "CAMERA_PHOTO_CONTENT", "REQUIRES_VIP_LEVEL", "REQUIRES_VIP_LEVEL_FUNC")
        strings = {key: language[key] for key in keys}
        (output / "CameraStrings.json").write_text(json.dumps(strings, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

        subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-loglevel", "error", "-y", "-i", "pipe:0",
                        "-map_metadata", "-1", "-c:a", "pcm_s16le", str(output / "CameraShutterSound.wav")],
                       input=archive.read(APP + "SOUND_019.mp3"), check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT / "assets" / "ui" / "camera")
    args = parser.parse_args()
    generate(args.ipa, args.output)
