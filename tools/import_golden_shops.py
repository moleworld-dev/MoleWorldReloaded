"""Import the iPad assets and Simplified Chinese strings from ShoppingView and ShopItemsLayer."""
import argparse
import json
from pathlib import Path, PurePosixPath
import plistlib
from zipfile import ZipFile

from PIL import Image
from legacy_textures import atlas_frame, decode_texture


def export(ipa, out):
    root = PurePosixPath("Payload/MoleWorld.app")
    output = Image.new("RGBA",(1024,1024))
    entries = {}
    x = y = height = 0
    sources = {
        "hv_ui1iPad": ["frame1", "tiile", "star", "upgrade", *(f"lv{i}" for i in range(1,5))],
        "hv_goodsiPad": [str(i) for i in range(30201,30221)],
        "buttonsiPad": ["editdelete1"],
        "zh-Hans.lproj/buttons_localiPad": ["buttonshop1","buttonusemoney1","enterhotel","title_goods"],
    }
    keys = ("INFOLABEL_IDEL_SHOP","INFOLABEL_SALE_SHOP","INFOLABEL_UPGRAD_SHOP","REMOVE_BUILDING_TITLE",
            "REMOVE_BUILDING_CONTENT","SALE_ITEM_USING_VIPGOLD","REQUIRES_SHOP_LEVEL","NO_IDLE_FARMER",
            "NO_GOLD_TITLE","NO_VIPGOLD_TITLE","USE_VIPGOLD_TITLE","USE_VIPGOLD_CONTENT",
            "NO_GOLD_CONTENT","NO_VIPGOLD_MESSAGE","NO_VIPGOLD_CONTENT","NO_IDLE_FARMER_MESSAGE","REQUIRES_LEVEL_SHOP",
            "USE_VIPGOLD_UPGRADE_CONTENT","UPGRADE_SHOP_PROMPT","TIME_LEFT","REQUIRES_ANOTHER_OBJECT",
            "HOURS","HOUR","MINUTES","MINUTE","SECONDS","SECOND")
    with ZipFile(ipa) as z:
        for source, records in sources.items():
            path=root/source
            meta=plistlib.loads(z.read(str(path.with_suffix(".plist"))))
            sheet=decode_texture(z.read(str(path.parent / meta["metadata"]["textureFileName"])))
            for key in records:
                image=atlas_frame(sheet,meta["frames"][key+".png"]);w,h=image.size
                if x+w>1024: x,y,height=0,y+height+1,0
                output.paste(image,(x,y));entries[key]=[x,y,w,h];x+=w+1;height=max(height,h)
        strings=plistlib.loads(z.read(str(root/"zh-Hans.lproj/Localizable.strings")))
    if y+height>1024:raise ValueError("Store art exceeds atlas size")
    out.mkdir(exist_ok=True,parents=True)
    output.crop((0,0,1024,y+height)).save(out/"GoldenShopAtlas.png")
    (out/"GoldenShopArt.json").write_text(json.dumps({"frames":entries,"strings":{k:strings[k] for k in keys}},
        ensure_ascii=False,separators=(",",":"))+"\n",encoding="utf8")


if __name__=="__main__":
    p=argparse.ArgumentParser(description=__doc__);p.add_argument("ipa",type=Path)
    p.add_argument("--out",type=Path,default=Path(__file__).resolve().parents[1]/"assets/regions/golden-shops")
    opts=p.parse_args();export(opts.ipa,opts.out)
