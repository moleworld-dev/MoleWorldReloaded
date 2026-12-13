"""Compare the restored clips against the manor stills and optionally render a strip of motion."""

import argparse
import hashlib
import json
from pathlib import Path
from functools import lru_cache
import struct
from zipfile import ZipFile

from PIL import Image, ImageChops, ImageDraw, ImageStat

ROOT=Path(__file__).resolve().parents[2]


def check_touch_clips(output, ipa):
    from import_scenery import Sources, moving_action

    interactions = json.loads((output/"presentation.json").read_text())["interactions"]
    with ZipFile(ipa) as archive:
        source = Sources(archive)
        # Check the generated table against the source bytes, including order and membership.
        table = struct.unpack_from("<31I", source.read("MoleWorld"), 0x908EB4 - 0x4000)
        assert tuple(map(int, interactions)) == table

        @lru_cache(None)
        def packed(name):
            image = Image.open(output/(name+".png")).convert("RGBA")
            path = output/(name+"Motion.json") if name.startswith("store_") else output/"data"/(name+".json")
            data = json.loads(path.read_text())
            assert data["tickRate"] == 24
            return image, data

        @lru_cache(None)
        def module_pixels(image_name, rect, original):
            image = source.sheet(image_name+"iPad.png") if original else packed(image_name)[0]
            x, y, width, height = rect
            assert 0 <= x <= x + width <= image.width and 0 <= y <= y + height <= image.height
            return width, height, image.crop((x, y, x + width, y + height)).tobytes()

        display = {}
        if (output/"store_motion.json").is_file():
            store = json.loads((output/"store_motion.json").read_text())["animations"]
            for key, binding in store.items():
                if "mapOrigin" in binding:
                    ox, oy = binding["mapOrigin"]
                    display[key] = dict(**binding, overlay=False, ox=ox, oy=oy)
            assert len(display) == 12
        for key, binding in [*interactions.items(), *display.items()]:
            name, default = source.actions[key]
            modules, frames, actions = source.animation(name)
            source_keys = actions[default + 1]
            assert moving_action(source_keys)
            ox, oy = source.action_still(key)[2]
            assert (binding["overlay"], binding["ox"], binding["oy"]) == (False, -ox, -oy), key
            sheet = binding["sheet"]
            _, data = packed(sheet)
            for before, after in zip(source_keys, data["actions"][binding["action"]], strict=True):
                assert tuple(before[1:]) == tuple(after[1:]), key
                for old, new in zip(frames[before[0]], data["frames"][after[0]], strict=True):
                    assert tuple(old[1:]) == tuple(new[1:]), key
                    expected = module_pixels(name, tuple(modules[old[0]]), True)
                    actual = module_pixels(sheet, tuple(data["modules"][new[0]]), False)
                    assert expected == actual, key
    print(f"{len(interactions)} original touch actions and {len(display)} placed shop actions match all source keys, transforms, module pixels and idle origins.")


def check(output, preview=None):
    meta=json.loads((output/"presentation.json").read_text())
    manor=output.parent/"manor"

    @lru_cache(None)
    def load_sheet(name):
        atlas=Image.open(output/(name+".png")).convert("RGBA")
        sheet=json.loads((output/"data"/(name+".json")).read_text())
        return atlas,sheet

    def paint(binding, key, canvas, x, y, flip=False):
        image,sheet=load_sheet(binding["sheet"])
        frame,_,kx,ky,flags=key
        assert flags==0
        for mi,dx,dy,pflags in sheet["frames"][frame]:
            assert pflags in (0,1)
            u,v,w,h=sheet["modules"][mi]
            assert 0<=u and u+w<=image.width and 0<=v and v+h<=image.height
            if not (w and h):
                continue
            part=image.crop((u,v,u+w,v+h))
            if pflags==1:
                part=part.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            left=kx+dx
            if flip:
                left=-left-w
                part=part.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            canvas.alpha_composite(part,(round(x+left),round(y+ky+dy)))

    examples=[]
    for name,binding in meta["objects"].items():
        number=name.split("_")[-1]
        base=Image.open(manor/"sprites"/("object-"+number+".png")).convert("RGBA")
        _,sheet=load_sheet(binding["sheet"])
        action=sheet["actions"][binding["action"]]
        w,h=base.size
        snapshots=[]
        for key in action:
            if not key[1]:
                continue
            pic=Image.new("RGBA",(w+160,h+160))
            if binding["overlay"]:
                pic.alpha_composite(base,(80,80))
            paint(binding,key,pic,80+binding["ox"],80+binding["oy"])
            snapshots.append(pic)
        if len({hashlib.sha256(im.tobytes()).digest() for im in snapshots})<2:
            raise ValueError(f"Identical visible keyframes: {number}")
        if not binding["overlay"]:
            for flip in (False,True):
                pic=Image.new("RGBA",base.size)
                ox=base.width-binding["ox"] if flip else binding["ox"]
                paint(binding,action[0],pic,ox,binding["oy"],flip)
                expected=base.transpose(Image.Transpose.FLIP_LEFT_RIGHT) if flip else base
                if binding["sheet"]=="wildlife":
                    # Its source animation is RGBA4444; the static source is a
                    # full-color store export. Geometry and alpha still match.
                    difference=ImageStat.Stat(ImageChops.difference(pic,expected)).mean
                    if difference[3]==0 and max(difference[:3])<3:
                        continue
                if pic.tobytes()!=expected.tobytes():
                    raise ValueError(f"Static reference differs from animation start: {number} flip={flip}")
        if number in ("10005","6012","14057","14280","14524","10001"):
            examples.append((number,snapshots[0],snapshots[len(snapshots)//2]))

    catalogue=json.loads((manor/"shop-art.json").read_text("utf-8"))["items"]
    @lru_cache(None)
    def catalogue_image(name):
        return Image.open(manor/name).convert("RGBA")
    for number,binding in meta["placed"].items():
        region=catalogue[number]["world"]
        x,y,w,h=(region[k] for k in ("x","y","w","h"))
        base=catalogue_image(region["image"]).crop((x,y,x+w,y+h))
        _,sheet=load_sheet(binding["sheet"])
        keys=[key for key in sheet["actions"][binding["action"]] if key[1]]
        poses=set()
        for key in keys:
            pic=Image.new("RGBA",(w+320,h+320))
            paint(binding,key,pic,160+binding["ox"],160+binding["oy"])
            poses.add(hashlib.sha256(pic.tobytes()).digest())
        if len(poses)<2:
            raise ValueError(f"Player-placed {number} has no visible movement")
        if binding["overlay"]:
            continue
        first=next(key for key in keys if any(sheet["modules"][p[0]][2] and sheet["modules"][p[0]][3]
                                               for p in sheet["frames"][key[0]]))
        for flip in (False,True):
            pic=Image.new("RGBA",base.size)
            ox=base.width-binding["ox"] if flip else binding["ox"]
            paint(binding,first,pic,ox,binding["oy"],flip)
            expected=base.transpose(Image.Transpose.FLIP_LEFT_RIGHT) if flip else base
            difference=ImageStat.Stat(ImageChops.difference(pic,expected)).mean
            if binding["sheet"]=="wildlife" and difference[3]==0 and max(difference[:3])<3:
                continue
            if pic.tobytes()!=expected.tobytes():
                raise ValueError(f"Player-placed {number} pose does not match catalogue world art (flip={flip})")
    for actor in meta["water"]:
        _,sheet=load_sheet(actor["sheet"])
        action=sheet["actions"][actor["action"]]
        keys=[]
        for key in action:
            pic=Image.new("RGBA",(360,290))
            paint(actor,key,pic,180,160)
            keys.append(pic)
        assert len({hashlib.sha256(im.tobytes()).digest() for im in keys})>1
        if actor["sheet"]=="river" and actor["action"]==0 and not any(e[0]=="River" for e in examples):
            examples.append(("River",keys[0],keys[len(keys)//2]))
    if preview:
        page=Image.new("RGB",(220*len(examples),250),(95,165,77))
        draw=ImageDraw.Draw(page)
        for i,(name,first,second) in enumerate(examples):
            bounds=first.getbbox();right=second.getbbox()
            clip=(min(bounds[0],right[0]),min(bounds[1],right[1]),max(bounds[2],right[2]),max(bounds[3],right[3]))
            for row,im in enumerate((first,second)):
                im=im.crop(clip);im.thumbnail((210,108))
                page.paste(im,(220*i+(220-im.width)//2,22+110*row),im)
            draw.text((220*i+5,5),name)
        page.save(preview)
    print(f"{len(meta['objects'])} fixed and {len(meta['placed'])} player-placed clips move; replacement starts match both facing directions. "
          f"{len(meta['water'])} animated water/plane placements verified.")


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output",type=Path,default=ROOT/"assets/scenery")
    parser.add_argument("--preview",type=Path)
    parser.add_argument("--ipa",type=Path,help="Also verify all touch clips against the original executable and texture sheets.")
    args=parser.parse_args()
    check(args.output,args.preview)
    if args.ipa:
        check_touch_clips(args.output,args.ipa)

