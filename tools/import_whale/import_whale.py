"""Import the original activity-reward beluga and its two interaction sounds."""
import argparse
import json
from pathlib import Path
import plistlib
import subprocess
import sys
from zipfile import ZipFile

import imageio_ffmpeg

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT / "tools"))
sys.path.insert(0,str(ROOT / "tools" / "import_manor"))
from import_manor import Sources
from import_story.table_reader import read_table


def generate(ipa):
    out = ROOT / "assets" / "whale"
    out.mkdir(parents=True,exist_ok=True)
    with ZipFile(ipa) as archive:
        source = Sources(archive)
        sheet, action = source.actions["31198"]
        assert sheet == "31198_asprite" and action == 0 and source.actions["33001"][0] != sheet
        modules,frames,actions = source.animation(sheet)
        still,_,(x,y) = source.action_still("31198")
        assert len(actions) == 1 and sum(key[1] for key in actions[0]) == 138
        # Use the same bottom-centre placement as the original first-frame shop image.
        meta = dict(tickRate=24,modules=modules,frames=frames,actions=actions,grounds=[[x+still.width//2,y+still.height]])
        (out/"WhaleBabyAnimation.json").write_text(json.dumps(meta,separators=(",",":"))+"\n",encoding="utf8")
        source.sheet(sheet+"iPad.png").save(out/"WhaleBabySheet.png",optimize=True)
        prop = next(r for r in read_table(archive,"property.dat") if r["ID"] == "31198")
        collected = next(r["Name"] for r in plistlib.loads(source.read("sound.plist")) if int(r["ID"]) == 99)
        for name,original in [("WhaleBabyVoice",prop["music"]+".mp3"),("WhaleCollect",collected)]:
            subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),"-nostdin","-loglevel","error","-y",
                "-i","pipe:0","-map_metadata","-1","-c:a","pcm_s16le",str(out/(name+".wav"))],
                input=source.read(original),check=True)
            print(f"{name} <- {original}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa",type=Path)
    generate(parser.parse_args().ipa)
