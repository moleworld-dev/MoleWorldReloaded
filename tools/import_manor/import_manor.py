"""Convert the original 5.5.0 summer and winter manors to portable WindEngine scenes."""

import argparse
from collections import deque
from functools import lru_cache
import hashlib
import json
from pathlib import Path
import plistlib
import re
import struct
import sys
from zipfile import ZipFile

from PIL import Image, ImageChops, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
from import_asprite.import_asprite import decode
from import_story.table_reader import APP_ROOT, read_table
from legacy_textures import atlas_frame, decode_texture
from shop_art import build_shop

GRID_W, GRID_H = 185, 36
WORLD_W, WORLD_H = 5580, 1110
LEFT = 36 * 30
BINARY_HASH = "39acc2107d97c4f309734814540ae306fab19a121a0a331231aaad52b773f07c"
ATLASES = ("scenesRoadItemsiPad", "store1iPad", "scenesShareStore1iPad", "scenesShareStore2iPad",
           "BackgroundTextureiPad", "uncompressPiciPad", "newanimiPhone-hd")


def pair(value):
    return tuple(float(i) for i in re.findall(r"-?\d+(?:\.\d+)?", value))


def unpack_map(raw):
    archive = plistlib.loads(raw)
    objects = archive["$objects"]

    def resolve(value):
        if isinstance(value, plistlib.UID):
            return resolve(objects[value.data])
        if isinstance(value, dict):
            if "NS.keys" in value:
                return {resolve(k): resolve(v) for k, v in zip(value["NS.keys"], value["NS.objects"], strict=True)}
            if "NS.objects" in value:
                return [resolve(v) for v in value["NS.objects"]]
            return {k: (objects[v.data]["$classname"] if k == "$class" else resolve(v)) for k, v in value.items()}
        return value

    return resolve(archive["$top"]["root"])


def grid_point(x, y):
    return (30 + 30 * x, 30 + 30 * y - 15 * (x % 2))


def footprint(x, y, width, height):
    """Map tile:offsetX:offsetY:, positive offsets in the footprint (0x281e8)."""
    for dx in range(width):
        for dy in range(height):
            yield x + dx - dy, y - (dx + dy + x % 2) // 2


def metadata_from_executable(data):
    if hashlib.sha256(data).hexdigest() != BINARY_HASH:
        raise ValueError("Expected MoleWorld 5.5.0 armv7 executable")
    # Both file-backed segments of this Mach-O have vmaddr - fileoff == 0x4000.
    def u(address):
        return struct.unpack_from("<I", data, address - 0x4000)[0]

    def cf(address):
        off = u(address + 8) - 0x4000
        return data[off:off + u(address + 12)].decode("ascii")

    actions = {}
    for index in range(550):
        address = 0x9C98F8 + index * 12
        key, action, sheet = (cf(u(address + offset)) for offset in (0, 4, 8))
        actions.setdefault(key, (sheet, int(action)))

    # Map setBkgTiles (0x27b4c), map coordinates stored as native {line,column}.
    terrain = {}
    for address, count, flag in [(0xB38E48, 182, 2), (0xB393F8, 195, 2), (0xB39A10, 115, 4),
                                 (0xB3A718, 126, 0x2000), (0xB39DA8, 290, 1), (0xB3A6B8, 12, 1)]:
        for i in range(count):
            line, column = struct.unpack_from("<ii", data, address - 0x4000 + 8 * i)
            pos = column + 36, line
            terrain[pos] = terrain.get(pos, 0) | flag
    return actions, terrain


class Sources:
    def __init__(self, archive):
        self.archive = archive
        self.actions, self.terrain = metadata_from_executable(self.read("MoleWorld"))
        self.frames = {}
        for atlas in ATLASES:
            self.frames[atlas] = plistlib.loads(self.read(atlas + ".plist"))
        self.colors = {row["ID"]: row for row in plistlib.loads(self.read("ObjectColor.plist"))}

    def read(self, name):
        return self.archive.read(APP_ROOT + name)

    @lru_cache(maxsize=12)
    def sheet(self, name):
        return decode_texture(self.read(name))

    def find(self, name):
        for atlas, data in self.frames.items():
            if name in data["frames"]:
                image = self.sheet(data["metadata"]["textureFileName"])
                return atlas_frame(image, data["frames"][name]), f"{atlas}.plist#{name}"
        return None

    def find_id(self, key):
        return self.find(hashed_name(key))

    @lru_cache(maxsize=None)
    def animation(self, sheet):
        return decode(self.read(sheet + "iPad.dat"))

    def action_still(self, key, offset=0):
        sheet, action = self.actions[key]
        action += offset
        modules, frames, actions = self.animation(sheet)
        bitmap = self.sheet(sheet + "iPad.png")
        # Use the first visible key in the object's authored daytime action.
        for frame, _, key_x, key_y, transform in actions[action]:
            parts = []
            for module, px, py, flags in frames[frame]:
                x, y, w, h = modules[module]
                if not w or not h:
                    continue
                part = bitmap.crop((x, y, x + w, y + h))
                parts.append((transform_image(part, flags), px, py))
            if not parts:
                continue
            left, top = min(p[1] for p in parts), min(p[2] for p in parts)
            width = max(x + im.width for im, x, y in parts) - left
            height = max(y + im.height for im, x, y in parts) - top
            frame_image = Image.new("RGBA", (width, height))
            for im, x, y in parts:
                frame_image.alpha_composite(im, (x - left, y - top))
            return (transform_image(frame_image, transform), f"{sheet}iPad.dat#action={action};frame={frame}",
                    (left+key_x,top+key_y))
        return None

    def object_image(self, number, prop):
        key = str(number)
        # Match StableAnimation getStaticImageWithData:store:flags:offset: (0xf6b98).
        if key in self.colors:
            spec = self.colors[key]
            image, source = self.find(hashed_name(spec["roomid"]))
            tint = tuple(map(int, spec["RGB"].strip(",").split(",")))
            return ImageChops.multiply(image, Image.new("RGBA", image.size, tint + (255,))), source + "+ObjectColor.plist"
        if key in self.actions and prop.get("rest_place") != "3":
            result = self.action_still(key)
            if result:
                return result[:2]
        for name in [hashed_name(key), key + "_1.png", hashed_name(prop.get("anonym", key))]:
            result = self.find(name)
            if result:
                return result
        # getStaticFrameWithData: (0xF72E0) tries ASprite.firstSpriteFrame after
        # both sprite-cache lookups, even for rest_place 3. This path returns
        # the source module, without the assembled object's offsets or flip.
        if key in self.actions:
            sheet, action = self.actions[key]
            modules, frames, actions = self.animation(sheet)
            frame = actions[action][0][0]
            if frames[frame]:
                module = frames[frame][0][0]
                x, y, w, h = modules[module]
                if w and h:
                    image = self.sheet(sheet + "iPad.png").crop((x, y, x + w, y + h))
                    return image, f"{sheet}iPad.dat#action={action};firstModule={module}"
        return None


def transform_image(image, flags):
    if flags & 1:
        image = image.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    if flags & 2:
        image = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    if flags & 4:
        image = image.transpose(Image.Transpose.ROTATE_270)
    return image


def hashed_name(name):
    return hashlib.md5(str(name).encode("ascii")).hexdigest() + ".png"


def save_background(src, output, *, include_animations=True):
    # Daytime base colors and positions from VillageLayer setBkg (0x32b9c).
    bg = Image.new("RGBA", (WORLD_W, WORLD_H), (74, 166, 57, 255))
    draw = ImageDraw.Draw(bg)
    for x, w, color in [(-830, 725, "#e3d092"), (-1080, 250, "#53afcb"), (4000, 500, "white")]:
        draw.rectangle((LEFT+x, 0, LEFT+x+w-1, WORLD_H-1), fill=color)
    draw.rectangle((LEFT+3880, 0, LEFT+4380-1, WORLD_H-960-1), fill="white")
    placements = plistlib.loads(src.read("Background.plist"))
    stills = []
    def z(item):
        return int(item.get("depth", 6 if int(item["animation"]) else 0))

    for item in sorted(placements, key=z):
        name = item["image"]
        # VillageLayer setBkg omits these two entries in 5.5.0.
        if name in ("tree8", "flower"):
            continue
        ax, ay = pair(item["anchor"])
        x, y = pair(item["position"])
        if int(item["animation"]):
            if not include_animations:
                continue
            action = "20003" if name == "huiji" else "heye_" + item["animation"]
            image, source, (dx, dy) = src.action_still(action)
            left, top = LEFT+x+dx, WORLD_H-y+dy
            stills.append({"action": action, "source": source, "position": item["position"]})
        else:
            image, _ = src.find(name + ".png")
            left, top = LEFT+x-image.width*ax, WORLD_H-y-image.height*(1-ay)
        if item.get("flip") == "YES":
            image = image.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
        bg.alpha_composite(image, (round(left), round(top)))
    chunks = []
    for x in range(0, WORLD_W, 1024):
        for y in range(0, WORLD_H, 768):
            chunk = bg.crop((x, y, min(x+1024, WORLD_W), min(y+768, WORLD_H)))
            name = f"terrain/{x}-{y}.png"
            chunk.convert("RGB").save(output / name)
            chunks.append({"image": name, "left": x, "top": y, "w": chunk.width, "h": chunk.height})
    return chunks, stills


def coord(pos):
    return {"x": pos[0], "y": pos[1]}


def tile_inside(pos):
    return 0 <= pos[0] < GRID_W and 0 <= pos[1] < GRID_H


def build(ipa, output, newsstand_ipa=None):
    (output / "sprites").mkdir(parents=True, exist_ok=True)
    (output / "terrain").mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        src = Sources(archive)
        props = {int(v["ID"]): v for v in read_table(archive, "property.dat")}
        names = {int(v["ID"]): v["name"] for v in read_table(archive, "zh-Hans.lproj/property_description.dat")}
        backgrounds, background_stills = save_background(src, output)
        sources = (("xiaotulv_map","scene.json"), ("xiaotulv_winter_map","winter-scene.json"))
        seasons = {}
        for map_name, _ in sources:
            values = unpack_map(src.read(map_name))
            seasons[map_name] = [dict(row, group=int(group)) for group in "1234567" for row in values[group]]
        icons = {}
        for no in sorted({row["objectId"] for records in seasons.values() for row in records}):
            item = src.object_image(no, props[no])
            if item is None:
                raise ValueError(f"Unable to resolve placed object {no} ({names.get(no, '')})")
            image, provenance = item
            path = f"sprites/object-{no}.png"
            image.save(output / path)
            icons[no] = dict(image=path, w=image.width, h=image.height, source=provenance, name=names.get(no, ""))

        src.sheet("1001iPhone-hd.png").save(output/"sprites"/"soil.png")
        for crop, number in (("spinach", 3001), ("potato", 3003)):
            for phase, name in ((2,"sprout"), (3,"watered"), (4,"growing"), (5,"mature"), (6,"withered")):
                src.sheet(f"{number}_{phase}iPhone-hd.png").save(output/"sprites"/f"{crop}-{name}.png")

        for map_name, filename in sources:
            records = seasons[map_name]
            selected = {no:icons[no] for no in sorted({v["objectId"] for v in records})}
            scene = assemble_scene(map_name, records, props, selected, src.terrain, backgrounds, background_stills, output)
            (output/filename).write_text(json.dumps(scene,ensure_ascii=False,separators=(",",":"))+"\n",encoding="utf-8")
            print(f"{map_name}: {len(records)} placements, {len(selected)} object assets, "
                  f"{len(scene['plots'])} reachable plots, spawn={scene['spawn']}")
        build_shop(src, props, icons, output, newsstand_ipa)


def crossing_terrain(sprites, terrain):
    fixed, occupied = set(), set()
    for sprite in sprites:
        group = sprite["source"]["group"]
        if group not in (3, 4, 5, 6, 7):
            continue
        site = footprint(sprite["x"], sprite["y"], sprite["widthTiles"], sprite["heightTiles"])
        if group in (6, 7):
            if sprite["objectId"] != 15001:
                fixed.update(site)
        elif sprite["layer"] == "object":
            occupied.update(site)
    snow = {p for p, flags in terrain.items() if flags == 0x2000 and tile_inside(p)}
    return {"clearableSnow": [coord(p) for p in sorted(snow - occupied - fixed)],
            "fixedCrossings": [coord(p) for p in sorted(fixed)]}


def assemble_scene(map_name, records, props, icons, terrain, backgrounds, background_stills, output, managed_buildings=False):
    sprites, plots = [], []
    blockers = {pos for pos in terrain if tile_inside(pos)}
    bridges, plot_cells = set(), set()
    for index, row in enumerate(records):
        number = row["objectId"]
        icon = icons[number]
        prop = props[number]
        # Object initWithMapData:type: @ 0x3af78. A regular sprite anchors at
        # length_x / (length_x + length_y), inverted on horizontal flip. Its
        # map width is length_y when unflipped, and length_x when flipped.
        width, height = int(prop["length_y"]), int(prop["length_x"])
        if row["isFlip"]:
            width, height = height, width
        sy, sx = map(int, pair(row["baseTile"]))
        x, y = sx + 36, sy
        tiles = set(footprint(x, y, width, height))
        center_x, center_y = grid_point(x, y)
        foot_x, foot_y = center_x, center_y + 15
        anchor_x = height / (width + height)
        depth = center_y - 7.5 * (width+height-2)
        left, top = round(foot_x-icon["w"]*anchor_x), round(foot_y-icon["h"])
        category = int(prop["type"])
        interactive = row["group"] == 2 or managed_buildings and row["group"] == 3
        layer = "plot" if interactive else "ground" if category == 4 else "object"
        sprite = {"objectId": number, "index": index, "x": x, "y": y, "widthTiles": width, "heightTiles": height,
                  "image": icon["image"], "w": icon["w"], "h": icon["h"], "left": left, "top": top, "depth": depth,
                  "layer": layer, "flip": row["isFlip"], "anchorX": anchor_x, "anchorY": 1,
                  "source": {k:v for k,v in row.items() if k not in ("objectId","isFlip")}}
        sprites.append(sprite)
        if layer == "plot":
            # Even 2x2 winter flower beds meet at a four-cell vertex. Choose the
            # nearest cell center within this bed with a stable front-first tie break.
            midpoint_x = center_x + 15*(width-height)
            def center_distance(tile):
                px, py = grid_point(*tile)
                return (px-midpoint_x)**2+(py-depth)**2, -py, px
            plot_x, plot_y = min(tiles,key=center_distance)
            plots.append(dict(x=plot_x,y=plot_y,baseX=x,baseY=y,left=left,top=top,depth=depth,
                              footX=foot_x,footY=foot_y,objectId=number,sourceCropId=row.get("cropId", 0)))
            plot_cells |= tiles
        elif category in (15,16):
            bridges |= tiles
        elif layer=="object" and category not in (10,):
            if row["group"] in (4,5) and (width > 1 or height > 1):
                # Keep the complete construction footprint on the object. The original
                # walker tests the boundary between two objIDs; our cell-center walker
                # needs one accessible rim on decorations to follow those boundaries.
                blockers.update(footprint(x, y, max(1,width-1), max(1,height-1)))
            else:
                blockers |= tiles
    blockers = {p for p in blockers - plot_cells - bridges if tile_inside(p)}
    plot_lookup = {(p["x"],p["y"]) for p in plots}
    open_tiles = {(x,y) for y in range(GRID_H) for x in range(GRID_W) if (x,y) not in blockers}
    spawn = choose_spawn(open_tiles, plot_lookup, sprites, output)
    # Porter isBridgeCanPut (0x3042c) fixes 15001 to {13,74}, unflipped.
    # Map setBkgTiles (0x27b4c) also sets the six reserved tiles to flag 0x80.
    water = {pos for pos,flags in terrain.items() if flags & 2 and tile_inside(pos)}
    bridge_cells = list(footprint(110,13,3,2))
    first_bridge = {"id":15001, "x":110, "y":13, "flip":False,
                    "cells":[coord(p) for p in bridge_cells],
                    "waterCells":[coord(p) for p in bridge_cells if p in water],
                    "alreadyPlacedInSource":any(s["objectId"]==15001 and (s["x"],s["y"])==(110,13) for s in sprites)}
    return {"version": 1, "sourceMap": map_name, "width": GRID_W, "height": GRID_H,
             "pixelWidth": WORLD_W, "pixelHeight": WORLD_H, "tileWidth": 60, "tileHeight": 30,
             "projection": "staggered-column", "spawn": coord(spawn), "plots": plots,
             "backgrounds": backgrounds, "sprites": sprites, "blocked": [coord(p) for p in sorted(blockers)],
             "objects": icons, "backgroundStills": background_stills,
             "water":[coord(p) for p in sorted(water)], "bridgeSites":[first_bridge],
             **crossing_terrain(sprites, terrain)}


def edge_neighbors(x, y):
    # Odd columns sit half a tile above even columns. A vertical step or a
    # two-column horizontal step only touches the tip of the next diamond.
    upper_y = y - x % 2
    return ((x-1, upper_y), (x+1, upper_y), (x-1, upper_y+1), (x+1, upper_y+1))


def choose_spawn(open_tiles, plots, sprites, output):
    # Pick a real path within reach of a group of original plots. Prefer a connected component
    # containing many plots, then a plot-adjacent position near the center of the crop area.
    remaining = set(open_tiles)
    choices = []
    while remaining:
        start = min(remaining)
        visited = {start}
        queue = deque([start])
        while queue:
            x,y = queue.popleft()
            for candidate in edge_neighbors(x,y):
                if candidate in remaining and candidate not in visited:
                    visited.add(candidate)
                    queue.append(candidate)
        remaining -= visited
        fields = visited & plots
        if not fields:
            continue
        if fields != plots:
            raise ValueError(f"Disconnected plots using shared diamond edges: {sorted(plots-fields)}")
        cx = sum(x for x,y in fields)/len(fields)
        cy = sum(y for x,y in fields)/len(fields)
        nearby = set(fields)
        distances = {}
        for steps in (1,2,3):
            nearby = {n for p in nearby for n in edge_neighbors(*p) if n in visited}
            for x,y in nearby-fields:
                distances.setdefault((x,y),steps)
        # At the world boundary the camera stops scrolling. Keep the initial
        # character and the nearest bed above the persistent bottom toolbar.
        choices.extend((steps,abs(x-cx)+abs(y-cy),x,y) for (x,y),steps in distances.items()
                       if 110 <= grid_point(x,y)[1] <= WORLD_H-125)
    if not choices:
        raise ValueError("No reachable starting tile next to a plot")
    @lru_cache(maxsize=None)
    def alpha(path):
        with Image.open(output / path) as image:
            return image.getchannel("A")

    def visibility(candidate):
        steps, distance, x, y = candidate
        foot_x,foot_y = grid_point(x,y)
        samples = [(foot_x+dx,foot_y-dy) for dy in (-12,0,4,16,32,48,56,68)
                   for dx in (-32,-18,-7,0,7,18,32)]
        front = set()
        base = set()
        crowded = set()
        for sprite in sprites:
            if sprite["layer"] == "ground":
                continue
            left,top,w,h = (sprite[k] for k in ("left","top","w","h"))
            if left>foot_x+32 or left+w<=foot_x-32 or top>foot_y+12 or top+h<=foot_y-68:
                continue
            mask = alpha(sprite["image"])
            for sx,sy in samples:
                px,py = sx-left,sy-top
                if 0<=px<w and 0<=py<h and mask.getpixel((w-1-px if sprite["flip"] else px,py)) >= 90:
                    if sprite["depth"]>foot_y and sprite["layer"]=="object" and abs(sx-foot_x)<=18 and sy<=foot_y:
                        front.add((sx,sy))
                    if sy>=foot_y-4 and abs(sx-foot_x)<=18:
                        base.add((sx,sy))
                    if sprite["layer"]=="object":
                        crowded.add((sx,sy))
        return len(front),len(base),len(crowded),steps,distance,x,y

    return min(map(visibility,choices))[-2:]


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--output", type=Path, default=ROOT/"assets"/"manor")
    parser.add_argument("--newsstand-ipa", type=Path, help="Re-extract the green newsstand from the 1.0.1 IPA")
    args = parser.parse_args()
    build(args.ipa, args.output, args.newsstand_ipa)

