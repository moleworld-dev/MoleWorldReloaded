"""Import the Red Maple activity's station/depth loot from MoleWorld 5.5.0."""

import argparse
import json
import plistlib
import subprocess
import sys
from pathlib import Path
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from import_story.table_reader import read_table
from legacy_textures import atlas_frame, decode_texture
import imageio_ffmpeg

ARCHIVE_FRAMES = {
    "voyage_board_big": "CaribbeanChart", "voyage_title_big": "CaribbeanTitle",
    "voyage_icon_ship": "CaribbeanShip", "voyage_title_explain": "CaribbeanRulesTitle",
    "voyage_button_word1": "CaribbeanRulesButton", "voyage_title_sea": "CaribbeanDiveTitle",
    "voyage_icon_radarfront": "CaribbeanRadarFront", "voyage_icon_radar": "CaribbeanRadarSweep",
    "voyage_icon_radarround": "CaribbeanRadarDot", "voyage_icon_box1": "CaribbeanBox1",
    "voyage_icon_box2": "CaribbeanBox2", "voyage_icon_box3": "CaribbeanBox3",
    "voyage_button_take": "CaribbeanTake",
}


def export_activity_art(ipa, target):
    prefix = "Payload/MoleWorld.app/"
    with ZipFile(ipa) as archive:
        info = plistlib.loads(archive.read(prefix + "Info.plist"))
        version = info.get("CFBundleShortVersionString", info.get("CFBundleVersion"))
        if version != "3.3.0":
            raise ValueError(f"Expected the 3.3.0 Caribbean atlas, got {version}")
        atlas = plistlib.loads(archive.read(prefix + "Caribbean.plist"))
        sheet = decode_texture(archive.read(prefix + atlas["metadata"]["textureFileName"]))
        for frame, resource in ARCHIVE_FRAMES.items():
            atlas_frame(sheet, atlas["frames"][frame + ".png"]).save(target / (resource + ".png"), optimize=True)
    print(f"{len(ARCHIVE_FRAMES)} Caribbean UI frames from iOS {version}")


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa",type=Path)
    parser.add_argument("--activity-art",type=Path,help="3.3.0 IPA containing the Caribbean iPad atlas")
    parser.add_argument("--root",type=Path,default=ROOT)
    args=parser.parse_args()
    assets=args.root/"assets/regions/caribbean"
    data=args.root/"src/MoleWorld.Simulation/Data"
    assets.mkdir(parents=True,exist_ok=True)
    data.mkdir(parents=True,exist_ok=True)
    prefix="Payload/MoleWorld.app/"
    with ZipFile(args.ipa) as archive:
        source=read_table(archive,"330_0.dat")
        strings=plistlib.loads(archive.read(prefix+"zh-Hans.lproj/Localizable.strings"))
        ids=[(16008,16007),(16013,16005),(16012,16004),(16016,16006),(16014,16003)]
        sites=[]
        for i,featured in enumerate(ids,1):
            desc="".join(strings[f"CARIBBEAN_SITE_GIFT_{i}"].split())
            pools=[]
            for depth in ("first","second","third"):
                entries=[]
                for row in source:
                    weight=int(row.get("caribbean_"+depth,0))
                    if row.get("index")!=str(i) or not weight: continue
                    id,_,amount=row["ID"].partition("_")
                    entries.append([int(id),int(amount or 1),weight])
                assert sum(e[2] for e in entries)==100
                pools.append(entries)
            sites.append(dict(name=desc.removeprefix("可在").removesuffix("获得"),featured=featured,pools=pools))
        for page,frame,name in [("uncompressUIiPhone-hd","voyage_icon_radarback.png","CaribbeanRadar"),
                                ("ActivityCenter","activity_bulletin_back.png","CaribbeanBulletin")]:
            atlas=plistlib.loads(archive.read(prefix+page+".plist"))
            sheet=decode_texture(archive.read(prefix+atlas["metadata"]["textureFileName"]))
            atlas_frame(sheet,atlas["frames"][frame]).save(assets/(name+".png"))
        subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),"-nostdin","-loglevel","error","-y","-i","pipe:0",
            "-map_metadata","-1","-c:a","pcm_s16le",str(assets/"CaribbeanScan.wav")],
            input=archive.read(prefix+"SOUND_200.mp3"),check=True)
    (data/"Caribbean.json").write_text(json.dumps(sites,ensure_ascii=False,separators=(",",":"))+"\n",encoding="utf8")
    print("5 original stations, 15 checked reward pools, 2 surviving UI frames")
    if args.activity_art:
        export_activity_art(args.activity_art, assets)


if __name__=="__main__":
    main()
