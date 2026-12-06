"""Restore the iPad HolidayVillageLayer, localized as 黄金岛, scene 10.

NewSceneUserInfoData.createAllNpcs 0x3237c4 seeds 101, 96 and 104. The first
and third use holiday_npc_asprite; 96 uses molele_asprite. NWanderTask sets a
destination in the active walk area and NpcAnimation.getOffsetByAnim:direction:
uses base+2 when walking away and base+1 for the idle animation. 

HolidayVillageLayer.setVillageBackground (0x239608) flips plane 20003 and
loops its action. It also places three "hailang" effects. The first two use
the base action and the last uses base+1. Normalize Cocos coordinates with
x+1380 and 1440-y. NewSceneShop.setTexture: (0x31eb7c) selects two actions
per shop stage starting at phase four; stocking a shop plays the second clip.
"""
import argparse
from pathlib import Path
import sys
from zipfile import ZipFile

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS / "import_scenery"))
from import_scenery import Sources, compact_sheet, write_json
from import_ui import export_frames


def export(ipa):
    output = TOOLS.parent / "assets/regions/resort"
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        src = Sources(archive)
        export_frames(archive, output, {"hv_ui1iPad":{"mole_small01":"ResortWorker"}})
        bindings = {}

        def group(resource, sheet, names):
            bindings.update(compact_sheet(src, sheet, [(k,a,None) for k,a in names.items()], output, resource))

        group("ResortCoast", "loading_asprite", {"plane":0, "surf":3, "surf2":4})
        group("ResortPeople", "holiday_npc_asprite", {f"{key}_{i}": src.actions[str(key)][1]+i
              for key in (101,104) for i in range(3)})
        group("ResortLele", "molele_asprite", {f"96_{i}":i for i in range(3)})
        stores = {}
        for number in range(30101,30106):
            start = src.actions[str(number)][1]
            for stage in range(4):
                for busy in (0,1):
                    stores[f"{number}_{stage+1}_{busy}"] = start + stage*2 + busy
        group("ResortStores", "shopping_asprite", stores)

        people = []
        for number in (101,96,104):
            image,_,(dx,dy) = src.action_still(str(number))
            people.append(dict(id=number,ground=dy+image.height,width=image.width,height=image.height))
        shops = {}
        for number in range(30101,30106):
            _,_,(dx,dy) = src.action_still(str(number))
            shops[number] = [dx,dy]
        write_json(output/"ResortSceneMotion.json",dict(bindings=bindings,people=people,shopBase=shops,
            plane=[3330,420],waves=[[3265,-10,0],[3265,840,0],[2730,1210,1]]))


if __name__ == "__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa",type=Path)
    export(parser.parse_args().ipa)
