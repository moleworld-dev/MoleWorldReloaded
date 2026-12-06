"""Rebuild the Golden Island iPad board and first-visit objects from MoleWorld 5.5.0."""

import argparse
from collections import deque
import json
from pathlib import Path
import plistlib
import struct
import sys
from zipfile import ZipFile

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(ROOT / "tools"), str(ROOT / "tools/import_manor")]
from import_manor import Sources, footprint, grid_point
from import_story.table_reader import read_table
from island_decor_motion import import_decor_motion
from island_economy import import_economy

W, H, SHIFT = 3540, 1440, 1380
COLS, ROWS = 117, 47
# HolidayVillageLayer setAreas: expansion mask 1, Cocos origin at bottom left.
# Visible (570,570,1590,870), walkable (570,570,1380,810).
WALK = (1950, 60, 3330, 870)
VISIBLE = (1950, 0, 3540, 870)


def paint_base(src):
    # setVillageBackground @ 0x239608 puts ocean/sand/ellipse behind the plist.
    bg = Image.new("RGBA", (W, H), (83, 175, 203, 255))
    circle = src.find("circle.png")[0].resize((1095, 1710), Image.Resampling.NEAREST)
    bg.alpha_composite(circle, (SHIFT - 3 - circle.width, H - 240 - circle.height))
    ImageDraw.Draw(bg).rectangle((SHIFT-30, 0, SHIFT-30+1860-1, H-270-1), fill=(238,214,139,255))
    children = plistlib.loads(src.read("newSceneBGiPad.plist"))["children"]
    assert len(children) == 188
    cache = {}
    for node in sorted(children, key=lambda n: n["posZ"]):
        assert node["relativeAnchor"] and node["anchorX"] == node["anchorY"] == .5
        assert all(node[k] == 255 for k in ["colorR","colorG","colorB","opacity"])
        name = node["filename"]
        if name not in cache:
            cache[name] = src.find(name)[0]
        image = cache[name]
        if node["flipX"]:
            image = image.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        if node["flipY"]:
            image = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
        w,h = round(image.width*node["scaleX"]), round(image.height*node["scaleY"])
        if (w,h) != image.size:
            image = image.resize((w,h), Image.Resampling.BILINEAR)
        if node["rotation"]:
            image = image.rotate(-node["rotation"], Image.Resampling.BICUBIC, expand=True)
        bg.alpha_composite(image, (round(node["posX"]-image.width*.5), round(H-node["posY"]-image.height*.5)))
    return bg, len(cache)


def original_terrain(executable):
    reserved = set()
    for start, count in [(0x9096C8,30),(0x9097B8,382),(0x90A3B0,423)]:
        for idx in range(count):
            line,column = struct.unpack_from("<ii",executable,start-0x4000+idx*8)
            if 0 <= line < ROWS and 0 <= column+46 < COLS:
                reserved.add((column+46,line))
    return reserved


def neighbors(tile):
    x,y = tile
    for nx in (x-1,x+1):
        for ny in (y, y-1 if x%2 else y+1):
            yield nx,ny


def reachable(tiles, start):
    todo = deque([start]); seen = {start}
    while todo:
        for tile in neighbors(todo.popleft()):
            if tile in tiles and tile not in seen:
                todo.append(tile); seen.add(tile)
    return seen


def build(ipa, output):
    output.mkdir(parents=True,exist_ok=True)
    data = dict(width=W,height=H,cols=COLS,rows=ROWS,visible=VISIBLE,walkArea=WALK,terrain=[],objects=[])
    with ZipFile(ipa) as archive:
        src = Sources(archive)
        for name in ("hv_bgiPad","hv_store1iPad","hv_store2iPad","hv_goodsiPad"):
            src.frames[name]=plistlib.loads(src.read(name+".plist"))
        board,frame_count = paint_base(src)
        for y in range(0,H,720):
            for x in range(0,W,900):
                image=board.crop((x,y,min(W,x+900),min(H,y+720)))
                name=f"GoldenIslandTerrain{x}_{y}"
                image.convert("RGB").save(output/(name+".png"))
                data["terrain"].append(dict(art=name,x=x,y=y,w=image.width,h=image.height))
        props={int(p["ID"]):p for p in read_table(archive,"propertyHV.dat")}
        names={int(p["ID"]):p["name"] for p in read_table(archive,"zh-Hans.lproj/property_descriptionHV.dat") if "name" in p}
        reserved=original_terrain(src.read("MoleWorld"))
        available={(x,y) for x in range(COLS) for y in range(ROWS)
                   if WALK[0] <= grid_point(x,y)[0] < WALK[2] and WALK[1] <= grid_point(x,y)[1] < WALK[3]}-reserved
        terrain_tiles=set(available)
        # LoadingHoliday.createDefaultMapData @ 0x252508. BaseTile is native {line,column}.
        for object_id,line,column in [(30101,22,42),(30002,11,39),(30001,15,26)]:
            prop=props[object_id]
            x,y=column+46,line
            width,height=int(prop["length_y"]),int(prop["length_x"])
            bitmap,source=src.object_image(object_id,prop)
            art="GoldenIslandItem"+str(object_id)
            bitmap.save(output/(art+".png"))
            cx,cy=grid_point(x,y)
            tiles=set(footprint(x,y,width,height))
            available-=tiles
            data["objects"].append(dict(id=object_id,name=names[object_id],art=art,source=source,
                x=x,y=y,left=round(cx-bitmap.width*height/(width+height)),top=cy+15-bitmap.height,
                width=bitmap.width,height=bitmap.height,depth=cy-7.5*(width+height-2),cells=sorted(tiles)))

        # Return plane tag 20003 is horizontally flipped in setVillageBackground.
        plane,source,(dx,dy)=src.action_still("20003")
        plane.transpose(Image.Transpose.FLIP_LEFT_RIGHT).save(output/"GoldenIslandPlane.png")
        data["plane"]=dict(art="GoldenIslandPlane",x=3330-dx-plane.width,y=420+dy,w=plane.width,h=plane.height,
                           source=source)
        # Choose a front-facing start inside the original unexpanded walk region, near the three structures.
        spawn=(83,16)
        assert spawn in available
        connected=reachable(available,spawn)
        for obj in data["objects"]:
            boundary=sorted({t for c in obj["cells"] for t in neighbors(c) if t in connected})
            assert boundary, obj["id"]
            obj["approach"]=boundary
        data["walkable"]=sorted(connected)
        fixed = {tuple(cell) for item in data["objects"] for cell in item["cells"]}
        data["economy"] = import_economy(archive,src,props,names,reserved|fixed,connected,spawn,output,reachable)
        import_decor_motion(src,data["economy"]["decor"],output)
        data["spawn"]=spawn
        cactus=src.object_image(32020,props[32020])[0]
        cactus.save(output/"GoldenIslandCactus.png")
        first=next(row for row in read_table(archive,"levelupHV.dat") if row["ID"]=="30002" and row["level"]=="1")
        quests=read_table(archive,"farmquestHV.dat")
        fruit=props[30204]
        data["rules"]=dict(houseGold=int(first["gold_reward"]),houseXp=int(first["xp_reward"]),
            houseSeconds=int(first["sale_finish_time"]),cactusCost=int(props[32020]["cost_gold"]),
            cactusValue=int(props[32020]["build_value"]),cactusXp=int(props[32020]["out_exp"]),
            firstQuestXp=int(quests[0]["rew_exp"]),cactusQuestCount=int(quests[1]["req_building"].split("/")[1]),
            cactusQuestXp=int(quests[1]["rew_exp"]),cactusQuestValue=int(quests[1]["rew_buildvalue"]),
            cactusQuestPotato=int(quests[1]["rew_potato"]),melonCost=int(fruit["cost_gold"]),
            melonSeconds=int(fruit["build_time"]),melonGold=int(fruit["out_gold"]),melonXp=int(fruit["out_exp"]))
    (output/"GoldenIslandMap.json").write_text(json.dumps(data,ensure_ascii=False,separators=(",",":"))+"\n",encoding="utf8")
    print(f"188 background placements / {frame_count} images, {len(reserved)} reserved terrain cells; "
          f"{len(connected)} connected cells after {len(terrain_tiles)-len(available)} occupied, 3 reachable buildings")


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa",type=Path)
    parser.add_argument("--output",type=Path,default=ROOT/"assets/regions/golden-island")
    args=parser.parse_args()
    build(args.ipa,args.output)
