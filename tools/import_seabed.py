"""Export retail activity 218's sprite frames using their full untrimmed Cocos sizes."""
import base64
import gzip
import json
import plistlib
import sys
from pathlib import Path
from zipfile import ZipFile
from PIL import Image
from legacy_textures import atlas_frame, decode_texture

def export(ipa):
    out=Path(__file__).resolve().parents[1]/"assets/ui/seabed"
    out.mkdir(parents=True,exist_ok=True)
    root="Payload/MoleWorld.app/"
    with ZipFile(ipa) as app:
        doc=plistlib.loads(app.read(root+"seabedseekingtreasure.plist"))
        image=decode_texture(app.read(root+doc["metadata"]["textureFileName"]))
        frames={n.removesuffix(".png").removeprefix("seabed_"):atlas_frame(image,record)
                for n,record in doc["frames"].items()}
        strings={k:v for k,v in plistlib.loads(app.read(root+"zh-Hans.lproj/Localizable.strings")).items()
                 if k.startswith("SEA_TREASURE_")}
        emitter=plistlib.loads(app.read(root+"star_continuous.plist"))
        (out/"SeabedStars.png").write_bytes(gzip.decompress(base64.b64decode(emitter.pop("textureImageData"))))
        (out/"SeabedContinuousStar.plist").write_bytes(plistlib.dumps(emitter,sort_keys=False))
    x=y=h=0
    boxes={}
    for key,im in sorted(frames.items(),key=lambda p:-p[1].height):
        if x+im.width>1024:
            x,y,h=0,y+h+2,0
        boxes[key]=[x,y,im.width,im.height]
        x+=im.width+2
        h=max(h,im.height)
    atlas=Image.new("RGBA",(1024,y+h))
    for key,(x,y,_,_) in boxes.items():
        atlas.paste(frames[key],(x,y))
    atlas.save(out/"SeabedAtlas.png")
    (out/"SeabedFrames.json").write_text(json.dumps(dict(frames=boxes,strings=strings),ensure_ascii=False,separators=(",",":"))+"\n",encoding="utf8")

if __name__=="__main__":
    export(sys.argv[1])
