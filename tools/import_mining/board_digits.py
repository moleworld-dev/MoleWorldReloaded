"""Append the bitmap clock and Chinese timer caption shared by MinerGame and Plow."""
import json
from pathlib import Path
import plistlib
from zipfile import ZipFile

from PIL import Image
from legacy_textures import atlas_frame, decode_texture


def add_counters(ipa, output: Path, board: str):
    base = "Payload/MoleWorld.app/"
    locale = base + "zh-Hans.lproj/"
    with ZipFile(ipa) as archive:
        fonts = plistlib.loads(archive.read(base + "fontiPad.plist"))
        width, height = fonts["font1_width"], fonts["font1_height"]
        numbers = decode_texture(archive.read(base + "font_1iPhone-hd.png"))
        assert numbers.size == (10*width,height)
        buttons = plistlib.loads(archive.read(locale + "buttons_localiPad.plist"))
        sheet = decode_texture(archive.read(locale + buttons["metadata"]["textureFileName"]))
        caption = atlas_frame(sheet, buttons["frames"]["timeleft1.png"])
    metadata = output / (board+".json")
    texture = output / (board+".png")
    keys = json.loads(metadata.read_text(encoding="utf-8"))
    sprites = [("timeleft1", caption)] + [
        (f"clock_{i}", numbers.crop((i*width,0,(i+1)*width,height))) for i in range(10)]
    with Image.open(texture) as game:
        atlas = Image.new("RGBA",(game.width,game.height+4+max(s.height for _,s in sprites)))
        atlas.paste(game,(0,0))
        y = game.height+2
    x = 2
    for key,image in sprites:
        atlas.paste(image,(x,y))
        keys[key] = [x,y,image.width,image.height]
        x += image.width+4
    assert atlas.height <= 2048 and x <= atlas.width
    atlas.save(texture)
    metadata.write_text(json.dumps(keys,separators=(",",":"))+"\n",encoding="utf-8")
