"""Extract the original iPad GreenhouseLayer, BouquetTradeItem, and FlowerStudioItem UI."""
import argparse
import base64
import gzip
import json
import plistlib
import subprocess
from pathlib import Path
from zipfile import ZipFile

import imageio_ffmpeg
from PIL import Image
from legacy_textures import atlas_frame, decode_texture


def export(ipa):
    dst = Path(__file__).resolve().parents[1] / "assets/ui/flower_studio"
    dst.mkdir(parents=True, exist_ok=True)
    prefix = "Payload/MoleWorld.app/"
    groups = {
        "buttonsiPad": ["studio_ditiao"],
        "commonui": ["studio_tip", "studio_button1", "studio_button2", "cropitemback", "cropitemback_2",
                     "plus", "denghao", "storebottom_2", "storeitemback_new"],
        "zh-Hans.lproj/buttons_localiPad": ["buttonsend"],
    }
    pictures = {}
    with ZipFile(ipa) as bundle:
        for name, frames in groups.items():
            table = plistlib.loads(bundle.read(prefix + name + ".plist"))
            texture = prefix + (Path(name).parent / table["metadata"]["textureFileName"]).as_posix()
            page = decode_texture(bundle.read(texture))
            for base in frames:
                pictures[base] = atlas_frame(page, table["frames"][base + ".png"])
        raw = bundle.read(prefix + "shine.png")
        decode_texture(raw).save(dst / "GreenhouseShine.png")
        emitter = plistlib.loads(bundle.read(prefix + "star.plist"))
        (dst / "GreenhouseStars.png").write_bytes(gzip.decompress(base64.b64decode(emitter.pop("textureImageData"))))
        (dst / "GreenhouseBurst.plist").write_bytes(plistlib.dumps(emitter, sort_keys=False))
        strings = plistlib.loads(bundle.read(prefix + "zh-Hans.lproj/Localizable.strings"))
        files = {n.rsplit("/", 1)[-1]: n for n in bundle.namelist()}
        sound = next(r["Name"] for r in plistlib.loads(bundle.read(prefix + "sound.plist")) if int(r["ID"]) == 59)
        subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-hide_banner", "-loglevel", "error", "-y", "-i",
                        "pipe:0", "-c:a", "pcm_s16le", str(dst / "GreenhouseCompose.wav")],
                       input=bundle.read(files[sound]), check=True)
    page = Image.new("RGBA", (1024, 768))
    x = y = 1
    h = 0
    regions = {}
    for name, image in sorted(pictures.items(), key=lambda i: -i[1].height):
        if x + image.width + 1 > page.width:
            x, y, h = 1, y + h + 2, 0
        if y + image.height >= page.height:
            raise ValueError("Flower studio atlas overflow")
        regions[name] = [x, y, image.width, image.height]
        page.paste(image, (x, y))
        x += image.width + 2
        h = max(h, image.height)
    page.crop((0, 0, page.width, y + h + 1)).save(dst / "GreenhouseAtlas.png")
    (dst / "GreenhouseFrames.json").write_text(json.dumps(dict(frames=regions, tip=strings["GREEN_HOUSE_TIPS"],
        shortage=strings["NOT_ENOUGH_FLOWER"]), ensure_ascii=False, indent=2) + "\n", encoding="utf8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    export(parser.parse_args().ipa)
