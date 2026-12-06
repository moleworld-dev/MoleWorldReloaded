"""Restore the Holiday Village cafe's original iPad building, task list, buttons and localized copy."""
import hashlib
import json
import plistlib
import sys
import subprocess
import imageio_ffmpeg
from pathlib import Path, PurePosixPath
from zipfile import ZipFile

from PIL import Image
from import_story.table_reader import read_table
from legacy_textures import atlas_frame, decode_texture


def export(ipa):
    root = PurePosixPath("Payload/MoleWorld.app")
    out = Path(__file__).resolve().parents[1]/"assets/regions/island-cafe"
    out.mkdir(parents=True,exist_ok=True)
    sheets = {
        "hv_ui1iPad": {n:n for n in ("cafeBackTop","cafeBackCenter","cafeBackButtom","cafe_questNew","cafe_quest_no","cafe_quest_yes","redpacket")},
        "zh-Hans.lproj/hv_buttons_localiPad": {n:n for n in ("cafe_getReward","cafe_questDoing","cafe_questDone","cafe_recieveQuest","cafe_shopTitle","cafe_takeQuest")},
        "hv_store2iPad": {str(n):hashlib.md5(str(n).encode("ascii")).hexdigest() for n in (32031,31010,31012)},
        "commonui": {"discount_line":"discount_line"}
    }
    images={}
    with ZipFile(ipa) as z:
        for name, keys in sheets.items():
            path=root/name
            doc=plistlib.loads(z.read(str(path.with_suffix(".plist"))))
            pixels=decode_texture(z.read(str(path.parent/doc["metadata"]["textureFileName"])))
            for key,frame in keys.items():
                images[key]=atlas_frame(pixels,doc["frames"][frame+".png"])
        strings=plistlib.loads(z.read(str(root/"zh-Hans.lproj/Localizable.strings")))
        strings={k:v for k,v in strings.items() if k in ("ACHIEVEMENT_REWARD","CAFE_QEUST_LIST_FULL_HINT",
                "NOT_HAVE_CAFE_QUEST","MOLE_SHORTAGE_HINT")}
        source=next(r["music"] for r in read_table(z,"propertyHV.dat") if r["ID"]=="32031")+".mp3"
        subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),"-nostdin","-loglevel","error","-y","-i","pipe:0",
            "-map_metadata","-1","-c:a","pcm_s16le",str(out/"IslandCafeTouch.wav")],input=z.read(str(root/source)),check=True)
        lines={row["ID"]:row["take_content"] for row in read_table(z,"zh-Hans.lproj/cafeQuest_descriptionHV.dat")}
    images.pop("32031").save(out/"IslandCafeHouse.png")
    placements,frames={},{}
    x=y=row=0
    for key,pic in sorted(images.items(),key=lambda kv:-kv[1].height):
        if x+pic.width>2048:
            x,y,row=0,y+row+2,0
        placements[key]=(x,y)
        frames[key]=[x,y,pic.width,pic.height]
        x+=pic.width+2
        row=max(row,pic.height)
    atlas=Image.new("RGBA",(2048,y+row))
    for key,pic in images.items():
        atlas.paste(pic,placements[key])
    atlas.save(out/"IslandCafeAtlas.png")
    (out/"IslandCafeArt.json").write_text(json.dumps(dict(frames=frames,strings=strings,lines=lines),
        ensure_ascii=False,separators=(",",":"))+"\n",encoding="utf8")


if __name__=="__main__":
    export(sys.argv[1])
