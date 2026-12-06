"""Recreate the original new player's main village from GameData.createDefaultMapData."""
import argparse
import json
from pathlib import Path
from zipfile import ZipFile

from import_manor import ROOT, Sources, assemble_scene, coord, edge_neighbors, footprint, read_table

# (ID, map group, original row, original column). All thirteen setIsFlip: calls pass zero.
# iOS 5.5.0 -[GameData createDefaultMapData] at 0x79418, groups 2, 3 and 4.
PLACEMENTS = [(1001, 2, 16, 50), (5001, 3, 10, 58), (6001, 3, 13, 48),
              (8001, 4, 15, 70), (8003, 4, 8, 78), (14011, 4, 23, 34), (14002, 4, 23, 21),
              (14005, 4, 5, 53), (14016, 4, 21, 34), (14016, 4, 8, 20), (14006, 4, 23, 74),
              (14006, 4, 6, 32), (14004, 4, 4, 42)]


def export(ipa):
    output = ROOT / "assets" / "manor"
    terrain = json.loads((output / "scene.json").read_text(encoding="utf-8"))
    with ZipFile(ipa) as archive:
        src = Sources(archive)
        props = {int(row["ID"]): row for row in read_table(archive, "property.dat")}
        names = {int(row["ID"]): row["name"] for row in read_table(archive, "zh-Hans.lproj/property_description.dat")}
        objects, rows = {}, []
        for number, group, row, column in PLACEMENTS:
            if number not in objects:
                image, provenance = src.object_image(number, props[number])
                path = f"sprites/object-{number}.png"
                image.save(output / path)
                objects[number] = dict(image=path, w=image.width, h=image.height, source=provenance, name=names[number])
            item = dict(objectId=number, group=group, baseTile=f"{{{row}, {column}}}", isFlip=False)
            if number == 1001:
                item.update(cropId=3001, farmState=4, ageSeconds=30)
            elif group == 3:
                item.update(buildingState=6 if number == 5001 else 4, ageSeconds=7200)
            rows.append(item)
        facilities = [row for row in rows if row["group"] in (2, 3)]
        decorations = [dict(id=number, x=column+36, y=line, flip=False)
                       for number, group, line, column in PLACEMENTS if group == 4]
        scene = assemble_scene("GameData.createDefaultMapData", facilities, props, objects, src.terrain,
                               terrain["backgrounds"], terrain["backgroundStills"], output, managed_buildings=True)
        # These placements belong to the player's save. A move or sale must reveal both
        # the original terrain and whatever natural collision was underneath the item.
        scene["initialDecor"] = decorations
        # The original maps do not store a walking player's position. Place the local avatar
        # at a walkable edge of the starting farm, outside all three supplied structures.
        occupied = {(v["x"], v["y"]) for v in scene["blocked"]}
        for sprite in scene["sprites"]:
            occupied.update(footprint(sprite["x"], sprite["y"], sprite["widthTiles"], sprite["heightTiles"]))
        for decor in decorations:
            prop = props[decor["id"]]
            occupied.update(footprint(decor["x"], decor["y"], int(prop["length_y"]), int(prop["length_x"])))
        front = (50 + 36, 16)
        options = [p for p in edge_neighbors(*front) if p not in occupied]
        scene["spawn"] = coord(next(p for p in options if p[1] >= front[1]))
        by_id = {r["objectId"]: r for r in rows if r["group"] in (2, 3)}
        scene["initialObjects"] = [dict(x=p["x"], y=p["y"], id=p["objectId"], **{
            k: v for k, v in by_id[p["objectId"]].items() if k in ("cropId", "buildingState", "ageSeconds")})
            for p in scene["plots"]]
        (output / "home.json").write_text(json.dumps(scene, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
        print(f"New player estate: {len(rows)} placements, {len(scene['initialObjects'])} interactive sites, spawn {scene['spawn']}")


if __name__ == "__main__":
    args = argparse.ArgumentParser(description=__doc__)
    args.add_argument("ipa", type=Path)
    export(args.parse_args().ipa)
