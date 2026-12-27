"""Export the manor's animated object parts, water timelines, and clean terrain patches."""

import argparse
from collections import defaultdict
from itertools import groupby
import json
import math
from pathlib import Path
import plistlib
import re
import struct
import sys
import tempfile
import xml.etree.ElementTree as ET
from zipfile import ZipFile

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT/"tools"/"import_manor"))
from import_manor import LEFT, WORLD_H, Sources, hashed_name, pair, save_background
from import_story.table_reader import read_table


def write_json(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, separators=(",",":"))+"\n", encoding="utf-8")


def moving_action(keys):
    return len({(frame,x,y,flags) for frame,ticks,x,y,flags in keys if ticks}) > 1


def placed_objects(manor, home, props):
    art = json.loads((manor/"shop-art.json").read_text("utf-8"))["items"]
    caribbean = json.loads((ROOT/"src/MoleWorld.Simulation/Data/Caribbean.json").read_text("utf-8"))
    rewards = {reward[0] for site in caribbean for pool in site["pools"] for reward in pool}
    initial = {o["id"] for field in ("initialObjects","initialDecor") for o in home[field]}
    placed = {}
    for key, entry in art.items():
        no = int(key)
        prop = props[no]
        # StableAnimation.addAnimation:finish: uses the object ID for these two rest_place types.
        # The white whale has its own touch-triggered playback and sound.
        if prop.get("rest_place") not in ("3","4") or no == 31198 or not entry["world"]:
            continue
        on_shelf = prop.get("shop_type") in ("1","2") and int(prop.get("shop_sub_type",0)) in range(1,7) and \
            "invalid" not in prop and (int(prop.get("cost_gold",0))>0 or int(prop.get("cost_vip_gold",0))>0)
        if on_shelf or no in initial or no in rewards:
            placed[key] = entry["world"]
    return placed


def sheets_for_objects(src, objects, props):
    by_sheet = defaultdict(list)
    for key,item in objects.items():
        if key not in src.actions:
            continue
        sheet, action = src.actions[key]
        _,_,actions = src.animation(sheet)
        if not moving_action(actions[action]):
            continue
        first = src.action_still(key)
        if first is None:
            continue
        base_w,base_h = item["w"],item["h"]
        # A type-3 rest object keeps its base artwork and has an independently
        # animated child at the footprint's upper midpoint (StableAnimation @ f51a8).
        overlay = props[int(key)].get("rest_place") == "3"
        if overlay:
            len_x, len_y = (int(props[int(key)][k]) for k in ("length_x","length_y"))
            ox = base_w*len_x/(len_x+len_y) + 30*(len_y-len_x)
            oy = base_h-15*(len_x+len_y)
        else:
            # The legacy still was cropped to the first visible frame's bounds.
            # Place that frame at the same top-left while retaining later offsets.
            ox,oy = (-v for v in first[2])
        by_sheet[sheet].append((key,action,dict(overlay=overlay,ox=ox,oy=oy)))
    sheet,action = src.actions["20003"]
    by_sheet[sheet].append(("background_plane",action,None))
    return by_sheet


def add_touch_interactions(src, props, groups):
    # ObjectManager.hasTouchingAnimation (0x479FC) visits 31 entries in __const.
    object_ids = struct.unpack_from("<31I", src.read("MoleWorld"), 0x908EB4 - 0x4000)
    if len(set(object_ids)) != len(object_ids):
        raise ValueError("Repeated native touching-animation ID")
    for number in object_ids:
        key = str(number)
        property_row = props.get(number)
        if property_row is not None and (property_row.get("rest_place") != "4" or
                                         int(property_row.get("day_night_tag", 0)) >= 3):
            raise ValueError(f"Unexpected touch-animation layout for {number}")
        sheet, idle_action = src.actions[key]
        # Object.processTouched plays the action after the object's default, once.
        # Both actions use the same node origin. The map still is cropped to the
        # default pose, so the touch clip keeps that pose's crop offset.
        action = idle_action + 1
        _, _, actions = src.animation(sheet)
        first = src.action_still(key)
        if first is None or not moving_action(actions[action]):
            raise ValueError(f"Missing original touch animation for {number}")
        ox, oy = (-value for value in first[2])
        groups[sheet].append(("touch_" + key, action, dict(overlay=False, ox=ox, oy=oy)))
    return object_ids


def compact_sheet(src, sheet, bindings, output, resource=None, *, scene_name=None):
    modules,frames,actions = src.animation(sheet)
    action_ids = sorted({action for _,action,_ in bindings})
    frame_ids = sorted({key[0] for a in action_ids for key in actions[a]})
    module_ids = sorted({part[0] for f in frame_ids for part in frames[f]})
    module_no = {index:i for i,index in enumerate(module_ids)}
    frame_no = {index:i for i,index in enumerate(frame_ids)}
    atlas = src.sheet(sheet+"iPad.png")
    # The original sheets contain dozens of unused NPCs and actions. Pack only the
    # referenced modules once, independent of their number of placements and frames.
    ordered = sorted(module_ids,key=lambda i:(-modules[i][3],-modules[i][2],i))
    band = max(max(modules[i][2]+2 for i in ordered), min(1024,math.ceil(math.sqrt(
        sum((modules[i][2]+2)*(modules[i][3]+2) for i in ordered)))))
    shelves=[]
    placements={}
    for i in ordered:
        sx,sy,w,h=modules[i]
        if sx+w>atlas.width or sy+h>atlas.height:
            raise ValueError(f"Module outside {sheet}: {modules[i]}")
        shelf=next((s for s in shelves if s[1]>=h+2 and s[2]+w+2<=band),None)
        if shelf is None:
            shelf=[shelves[-1][0]+shelves[-1][1] if shelves else 0,h+2,0]
            shelves.append(shelf)
        placements[i]=[shelf[2]+1,shelf[0]+1,w,h]
        shelf[2]+=w+2
    packed=Image.new("RGBA",(max(s[2] for s in shelves),shelves[-1][0]+shelves[-1][1]))
    for i,(left,top,w,h) in placements.items():
        x,y,_,_=modules[i]
        packed.paste(atlas.crop((x,y,x+w,y+h)),(left,top))
    data = {
        "tickRate":24, "modules":[placements[m] for m in module_ids],
        "frames":[[[module_no[m],x,y,flag] for m,x,y,flag in frames[i]] for i in frame_ids],
        "actions":[[[frame_no[f],ticks,x,y,flag] for f,ticks,x,y,flag in actions[a]] for a in action_ids],
        "grounds":[(0,0)]*len(action_ids)
    }
    name = scene_name or resource or "obj_" + sheet.replace("_asprite","")
    packed.save(output/(name+".png"))
    write_json(output/(name+"Motion.json") if resource else output/"data"/(name+".json"),data)
    return {key:dict(sheet=name,action=action_ids.index(action),**(binding or {})) for key,action,binding in bindings}


def resident_interactions(src, output):
    # FindWorkTask.PlayConsumeObjectEffect uses the action after the map object's idle pose.
    bindings = {}
    for key in ("14971", "14972", "14977"):
        sheet, idle = src.actions[key]
        ox, oy = (-value for value in src.action_still(key)[2])
        bindings.update(compact_sheet(src, sheet, [(key, idle + 1, dict(overlay=False, ox=ox, oy=oy))],
                                      output, scene_name="obj_resident_" + key))
    return bindings


def divine_prize_motion(src, output):
    # Animated prizes in 3.2.0's 120_0.dat that are absent from the ordinary shelves
    # and Caribbean rewards. The songbird already shares a previously packed action.
    groups = defaultdict(list)
    for key in ("14272", "14803", "14805", "14807", "14809"):
        sheet, action = src.actions[key]
        ox, oy = src.action_still(key)[2]
        groups[sheet].append((key, action, dict(overlay=False, ox=-ox, oy=-oy)))
    bindings = {}
    for sheet, entries in groups.items():
        name = "divine_" + sheet.removesuffix("_asprite")
        bindings.update(compact_sheet(src, sheet, entries, output, scene_name=name))
    return bindings


def additional_decorations(src, manor, props, existing, output):
    # Keep art used by events, gifts and older saves independent of the current shop.
    # Pack separately so existing references to action numbers remain stable.
    art = json.loads((manor / "shop-art.json").read_text("utf-8"))["items"]
    candidates = {key: entry["world"] for key, entry in art.items()
                  if key not in existing and entry["world"] and int(key) not in (1305, 31198)
                  and props[int(key)].get("type") == "14" and props[int(key)].get("rest_place") in ("3", "4")}
    bindings = {}
    for sheet, group in sorted(sheets_for_objects(src, candidates, props).items()):
        entries = [row for row in group if row[0] in candidates]
        if entries:
            name = "decor_" + sheet.removesuffix("_asprite")
            bindings.update(compact_sheet(src, sheet, entries, output, scene_name=name))
    return bindings


def common_scenery(src, output):
    from legacy_textures import atlas_frame
    ui = plistlib.loads(src.read("commonui.plist"))
    image = src.sheet(ui["metadata"]["textureFileName"])
    for frame, name in (("chufa", "resident_dispatch"), ("note1", "songbird_note1"), ("note2", "songbird_note2")):
        atlas_frame(image, ui["frames"][frame + ".png"]).save(output / (name + ".png"))
    shadow, _ = src.find(hashed_name("tumblerShadow"))
    shadow.save(output / "tumbler_shadow.png")


def xml_water(src, output):
    xml = ET.fromstring(src.read("river_config.xml")).find("layer")
    atlas = src.sheet("river_anim_1.png")
    atlas.save(output/"river.png")
    cw,ch = int(xml.attrib["width"]),int(xml.attrib["height"])
    columns = atlas.width//cw
    modules = [[i%columns*cw, i//columns*ch, int(entry.attrib["width"]),int(entry.attrib["height"])]
               for i,entry in enumerate(xml.findall("bitmap_index/key"))]
    for x,y,w,h in modules:
        assert x+w<=atlas.width and y+h<=atlas.height
    actions = []
    for node in sorted(xml.findall("movie/action"),key=lambda e:e.attrib["name"]):
        # The XML stores variant positions in a common Flash-stage coordinate system.
        # Rebase that stage to the first visible on-map heye pose used by 5.5.0.
        variant = int(node.attrib["name"])
        origin = src.action_still("heye_"+str(variant))[2]
        keys = [(int(k.attrib["index"]),int(k.attrib["x"]),int(k.attrib["y"])) for k in node]
        x0,y0=keys[0][1:]
        action=[]
        for (frame,x,y),run in groupby(keys):
            action.append([frame,len(list(run)),x-x0+origin[0],y-y0+origin[1],0])
        actions.append(action)
    assert sum(key[1] for clip in actions for key in clip)==int(xml.attrib["frames"])
    write_json(output/"data"/"river.json",dict(tickRate=24,modules=modules,
               frames=[[[i,0,0,0]] for i in range(len(modules))],actions=actions,grounds=[[0,0]]*len(actions)))


def fish_paths(src):
    # FishLayer.initWithFile:fish: (0x19b4a8) visits numeric names 0..count-1.
    # The first file skips 57 and has a trailing 58 that is never visited.
    paths = []
    for i, offset in enumerate((550, 1780), 1):
        points = plistlib.loads(src.read(f"fishPoint{i}.plist"))["children"]
        path = []
        for point in sorted(points, key=lambda p: int(p["name"])):
            if not 0 <= int(point["name"]) < len(points):
                continue
            assert not point["flipX"] and not point["flipY"]
            position = [LEFT + offset + int(point["posX"]), WORLD_H - int(point["posY"])]
            scale = [round(point[key], 3) for key in ("scaleX", "scaleY")]
            if scale != [1, 1] or point["opacity"] != 255:
                position.extend([*scale, int(point["opacity"])])
            path.append(position)
        paths.append(path)
    return paths


def ambient_wildlife(src, output):
    write_json(output / "fish_paths.json", fish_paths(src))
    atlas = Image.new("RGBA", (3 * 65, 58 + 3 * 54))
    for frame in range(3):
        bird, _ = src.find(f"14182_{frame + 1}.png")
        assert bird.size == (63, 56)
        atlas.paste(bird, (1 + frame * 65, 1))
        for kind in range(3):
            fish, _ = src.find(hashed_name(f"riverfish{kind}_{frame}"))
            assert fish.size == (26, 52)
            atlas.paste(fish, (1 + frame * 28, 59 + kind * 54))
    atlas.save(output / "ambient_wildlife.png")


def named_wildlife(src, output, scenes):
    active={k for scene in scenes for k in scene["objects"]}
    definitions=plistlib.loads(src.read("new_animation.plist"))
    modules,frames,actions,bindings=[],[],[],{}
    # Use one compact atlas made of the restored source-size frames. Rotations
    # and edge trimming in the original atlas are handled by the shared importer.
    images=[]
    for spec in definitions.values():
        key=spec["filenamePrefix"].strip("_")
        if key not in active:
            continue
        numbers=[int(v) for v in spec["animationFrames"].split(",")]
        repeats=[int(v) for v in spec["frameNum"].split(",")]
        unique={}
        keys=[]
        for number,count in zip(numbers,repeats,strict=True):
            if number not in unique:
                image,_=src.find(spec["filenamePrefix"]+str(number)+".png")
                unique[number]=len(images)
                images.append(image)
            keys.append([unique[number],round(100*float(spec["delay"])*count),0,0,0])
        bindings[key]=dict(sheet="wildlife",action=len(actions),overlay=False,ox=0,oy=0)
        actions.append(keys)
    if not images:
        return {}
    bitmap=Image.new("RGBA",(sum(im.width+2 for im in images),max(im.height for im in images)+2))
    x=1
    for i,im in enumerate(images):
        bitmap.paste(im,(x,1))
        modules.append((x,1,im.width,im.height)); frames.append([[i,0,0,0]])
        x+=im.width+2
    bitmap.save(output/"wildlife.png")
    write_json(output/"data"/"wildlife.json",dict(tickRate=100,modules=modules,frames=frames,
               actions=actions,grounds=[[0,0]]*len(actions)))
    return bindings


def build(ipa, manor, output):
    (output/"data").mkdir(parents=True,exist_ok=True)
    scenes=[json.loads((manor/name).read_text("utf-8")) for name in ("scene.json","winter-scene.json")]
    home=json.loads((manor/"home.json").read_text("utf-8"))
    with ZipFile(ipa) as archive:
        src=Sources(archive)
        src.sheet("smoke.png").convert("RGBA").save(output/"house_smoke.png")
        props={int(p["ID"]):p for p in read_table(archive,"property.dat")}
        fixed={k:v for scene in scenes for k,v in scene["objects"].items()}
        placed=placed_objects(manor,home,props)
        groups=sheets_for_objects(src,placed | fixed,props)
        holiday_props = {int(p["ID"]): p for p in read_table(archive, "propertyHV.dat")}
        touch_ids = add_touch_interactions(src, holiday_props | props, groups)
        objects={}
        for sheet,group in sorted(groups.items()):
            objects.update(compact_sheet(src,sheet,group,output))
        interactions = {str(number): objects.pop("touch_" + str(number)) for number in touch_ids}
        resident = resident_interactions(src, output)
        divine = divine_prize_motion(src, output)
        additional = additional_decorations(src, manor, props, placed | divine, output)
        common_scenery(src, output)
        ambient_wildlife(src, output)
        objects.update(named_wildlife(src,output,scenes))
        plane=objects.pop("background_plane")
        xml_water(src,output)
        background=[]
        for row in plistlib.loads(src.read("Background.plist")):
            if not int(row["animation"]):
                continue
            x,y=pair(row["position"])
            clip=plane if row["image"]=="huiji" else dict(sheet="river",action=int(row["animation"])-1)
            background.append(dict(**clip,x=LEFT+x,y=WORLD_H-y,flip=row["flip"]=="YES"))
        clean={}
        with tempfile.TemporaryDirectory(prefix="manor-motion-") as td:
            tmp=Path(td);(tmp/"terrain").mkdir()
            chunks,_=save_background(src,tmp,include_animations=False)
            for chunk in chunks:
                name=chunk["image"]
                data=(tmp/name).read_bytes()
                if data!=(manor/name).read_bytes():
                    key="bg_"+Path(name).stem.replace("-","_")
                    (output/(key+".png")).write_bytes(data)
                    clean["Manor_"+re.sub("[^A-Za-z0-9]","_",str(Path(name).with_suffix("")).replace("\\","/"))]=key
    presentation={"objects":{"Manor_sprites_object_"+k:v for k,v in objects.items() if k in fixed},
                  "placed":{k:v for k,v in objects.items() if k in placed} | divine | additional,
                  "interactions":interactions,"residentInteractions":resident,
                  "cleanBackgrounds":clean,"water":background}
    write_json(output/"presentation.json",presentation)
    print(f"{len(presentation['objects'])} fixed scenery IDs, {len(presentation['placed'])} player-placed IDs, "
          f"{len(interactions)} touch animations, {len(background)} background actors, {len(clean)} replaced terrain patches")
    for scene in scenes:
        count=sum(str(o["objectId"]) in objects for o in scene["sprites"])
        print(f"{scene['sourceMap']}: {count} moving placements")


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa",type=Path)
    parser.add_argument("--manor",type=Path,default=ROOT/"assets/manor")
    parser.add_argument("--output",type=Path,default=ROOT/"assets/scenery")
    args=parser.parse_args()
    build(args.ipa,args.manor,args.output)

