"""Export the 5.5.0 iPad village HUD and local service frames.

InGameScene.init (0x186A8) mounts UserInfoLayer and VillageMenuLayer independently.
UserInfoLayer.init (0x53A38) places the 223x148 plaque at the point table's
userinfo (4,768), then attaches the lower ribbon 8 px above its bottom. The
47x47 avatar uses a top-left anchor at userinfo_icon. Nickname, percent and
currency labels use Times New Roman at userinfo_font_size (16). LV and worker
counts are numbermap.png cells of 16x20; worker counts scale by (0.9,1.2).
setBackVisible: (0x568F0) exchanges the plaque for userinfobutton.png. The
expanded angle hit sprite adds 20 px to that frame's 27 px height.

VillageMenuLayer.init (0x5D468) places the 129x104 friend and build signs
15 px from the sides at y=52 from the bottom, with free shells at y=104*1.28.
onEnter (0x5EDF8) polls once a second. checkIdleTimeOfUserOperation (0x5FFD0)
hides the controls on tick 21. hideOrShowChild (0x5F570) moves them over 0.3 s.
VillageLayer.ccTouchesBegan (0x3548C) restores their positions before map input.
The localized buttonmainmenu1 frame belongs to NewStyleStoreMainLayer (0x3AE57C).

CustomerServiceLayer.showServiceLayer (0x3A3EA8) uses an opaque (240,181,89)
background, storeback.png, a title 20 px below the top and a 69x69 close item.
Its four native service cards are centered at (250,450), (780,450), (250,250),
(780,250) in bottom-up coordinates. Offline topics and links replace server
pages; the four labels in the original artwork are retained.
"""
import argparse
from pathlib import Path
import plistlib
from zipfile import ZipFile

from legacy_textures import atlas_frame, decode_texture

FRAMES = {
    "commonui": {"userinfobutton": "HomeFold", "button_achievement": "HomeAchievements"},
    "buttonsiPad": {"userinfoback_2": "HomeLetter"},
    "zh-Hans.lproj/buttons_localiPad": {"buttonFreeShells": "HomeFreeShells"},
    "ShareUIAddtion": {
        "buttonvipfunctions": "HomeClub", "buttonActionFunction": "HomeEvents",
        "buttonSurviceFunction": "HomeService", "buttonexchangelayer": "HomeExchange",
        "customer_service_title": "HomeServiceTitle", "service_hot_question": "HomeHotQuestions",
        "service_online_question": "HomeOnlineQuestions", "service_game_forum": "HomeForum",
        "service_look_recall": "HomeFeedback",
        "cafe_rewardsBoard": "HomeVipBoard", "vip_functions_title": "HomeVipTitle",
        "button_vip_small": "HomeVipDetails", "button_one_key_harvest_flowers": "HomeVipHarvestFlowers",
        "button_one_key_harvest_fruit": "HomeVipHarvestFruit", "button_one_key_harvest_doodads": "HomeVipGainAllOutput",
        "button_one_key_accelerate_crops": "HomeVipAccelerateCrops",
        "button_one_key_accelerate_buildings": "HomeVipAccelerateBuildings",
        "button_one_key_accelerate_flowers": "HomeVipAccelerateFlowers",
        "mole_hide": "HomeVipHideResidents", "mole_show": "HomeVipShowResidents"
    }
}


def export(ipa):
    out = Path(__file__).resolve().parents[1] / "assets" / "home_hud"
    out.mkdir(parents=True, exist_ok=True)
    with ZipFile(ipa) as archive:
        for page in range(1, 4):
            source = f"Payload/MoleWorld.app/zh-Hans.lproj/VIP_tutorials_{page}.png"
            decode_texture(archive.read(source)).save(out / f"HomeVipTutorial{page}.png")
        for atlas, frames in FRAMES.items():
            prefix = "Payload/MoleWorld.app/" + atlas
            table = plistlib.loads(archive.read(prefix + ".plist"))
            sheet = decode_texture(archive.read(prefix.rsplit("/", 1)[0] + "/" + table["metadata"]["textureFileName"]))
            for key, resource in frames.items():
                atlas_frame(sheet, table["frames"][key + ".png"]).save(out / (resource + ".png"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    export(parser.parse_args().ipa)
