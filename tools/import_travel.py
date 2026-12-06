"""Import the original island confirmation and compose previews of the three local layouts."""
from functools import lru_cache
import json
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

from PIL import Image

from legacy_textures import atlas_frame, decode_texture

ROOT=Path(__file__).resolve().parents[1]
APP="Payload/MoleWorld.app/"

def export(ipa):
    out=ROOT/"assets/regions/travel"
    out.mkdir(parents=True,exist_ok=True)
    with ZipFile(ipa) as archive:
        for stem,frames in {
            "buttonsiPad":{"messageboxback":"TravelMessage"},
            "zh-Hans.lproj/buttons_localiPad":{"buttonconfirm1":"TravelConfirm","buttoncancel1":"TravelCancel"},
        }.items():
            path=APP+stem
            data=plistlib.loads(archive.read(path+".plist"))
            sheet=decode_texture(archive.read(path.rpartition("/")[0]+"/"+data["metadata"]["textureFileName"]))
            for key,name in frames.items():
                atlas_frame(sheet,data["frames"][key+".png"]).save(out/(name+".png"))
        strings=plistlib.loads(archive.read(APP+"zh-Hans.lproj/Localizable.strings"))
        (out/"TravelMessages.json").write_text(json.dumps([strings["NEED_LEVEL_UNLOCK_ISLAND"],strings["GO_TO_NEW_ISLAND"]],
                ensure_ascii=False)+"\n",encoding="utf8")
    manor=ROOT/"assets/manor"
    shop=json.loads((manor/"shop-art.json").read_text(encoding="utf8"))["items"]
    catalog=json.loads((ROOT/"src/MoleWorld.Simulation/Data/ManorCatalog.json").read_text(encoding="utf8"))
    sizes={r["id"]:(r["sizeX"],r["sizeY"]) for r in catalog["items"]}
    @lru_cache(maxsize=96)
    def art(name):
        with Image.open(manor/name) as im: return im.convert("RGBA")
    for filename,tag in [("home","Home"),("scene","Summer"),("winter-scene","Winter")]:
        scene=json.loads((manor/(filename+".json")).read_text(encoding="utf8"))
        terrain=Image.new("RGBA",(scene["pixelWidth"],scene["pixelHeight"]))
        pieces=list(scene["sprites"])
        for placed in scene.get("initialDecor",[])+scene.get("initialObjects",[]):
            obj=placed["id"]
            if obj==1001: continue  # The initial field is in the source sprite list.
            book=shop.get(str(obj),{})
            variant={4:"1",5:"2",6:"3"}.get(placed.get("buildingState"))
            frame=book.get("variants",{}).get(variant) or book.get("world")
            if frame is None: continue
            x,y=placed["x"],placed["y"]
            sx,sy=sizes[obj]
            flip=placed.get("flip",False)
            anchor=(sy if flip else sx)/(sx+sy) if sx+sy else 0.5
            foot_y=45+30*y-15*(x%2)
            pieces.append(dict(image=frame["image"],left=round(30+30*x-anchor*frame["w"]),
                top=foot_y-frame["h"],depth=foot_y-15,frame=frame,flip=flip,layer="object"))
        ordered=sorted(pieces,key=lambda v:(v.get("layer")!="ground",v.get("depth",0)))
        for item in scene["backgrounds"]+ordered:
            im=art(item["image"])
            if frame:=item.get("frame"):
                x,y=frame["x"],frame["y"]
                im=im.crop((x,y,x+frame["w"],y+frame["h"]))
            if item.get("flip"): im=im.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            terrain.alpha_composite(im,(item["left"],item["top"]))
        terrain.thumbnail((470,96),Image.Resampling.LANCZOS)
        terrain.save(out/("Travel"+tag+".png"),optimize=True)

if __name__=="__main__":
    export(sys.argv[1])
