"""Extract the iPad speech panel and its two speaker pointers used by StoryLayer."""

import argparse
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from legacy_textures import atlas_frame,decode_texture
from import_story.table_reader import APP_ROOT


def import_dialogue_art(archive,images):
    plist=plistlib.loads(archive.read(APP_ROOT+"questuiiPad.plist"))
    sheet=decode_texture(archive.read(APP_ROOT+plist["metadata"]["textureFileName"]))
    images.mkdir(parents=True,exist_ok=True)
    for frame,name in [("talk","StoryTalkBack"),("talk_1","StoryTalkLeft"),("talk_2","StoryTalkRight")]:
        atlas_frame(sheet,plist["frames"][frame+".png"]).save(images/(name+".png"))


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa",type=Path)
    parser.add_argument("--out",type=Path,default=Path(__file__).resolve().parents[2]/"assets/story/Images")
    args=parser.parse_args()
    with ZipFile(args.ipa) as archive:
        import_dialogue_art(archive,args.out)
