"""Export the iPad FriendsVillageLayer / InviteFriendsLayer of MoleWorld 5.5.0.

VillageMenuLayer.onButtonFriendSelected: (0x615dc) opens both layers. The
village init (0x100274) defines the grass color and positions. onEnter
(0x100a88) calls setBackground (0x101784), which reads friendFront.plist,
omits tree8 and resolves numeric road names through the hashed atlas.
FriendVillageUnit (0x10bc98) uses the localized signs without rescaling.
FriendsVillageLayer.showBacktoButton: (0x103dd4) anchors return at (5,0).
InviteFriendsLayer.init (0x188b28) places the count at upper left and search
at upper right. The native number map uses 16x20 cells at scale (.85,1).
"""
import argparse
import json
from pathlib import Path
import plistlib
import sys
from zipfile import ZipFile

from PIL import Image, ImageOps

TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS / "import_manor"))
from import_manor import Sources
from import_story.table_reader import read_plist
from legacy_textures import atlas_frame, decode_texture

ART = {
    "ShareUIAddtion": {"friendsubject1": "FriendsOwn", "friendsubject1_1": "FriendsOwnDown",
                       "friendsubject": "FriendsOther", "friendsubject_1": "FriendsOtherDown",
                       "friendsubject_vip": "FriendsFeaturedResident", "friendsubject_1_vip": "FriendsFeaturedResidentDown"},
    "commonui": {"add_1": "FriendInviteAdd", "friendsubject_2": "FriendRemove",
                 "friendsubjectup_2": "FriendsFeaturedIcon", "friendsubject2": "FriendsVisitorBadge",
                 "friend_visitor_shine": "FriendsVisitorShine", "new_star": "FriendsVisitorStar"},
    "zh-Hans.lproj/buttons_localiPad": {"friendsubject_3": "FriendsRecommend", "friendsubject_4": "FriendsFeatured",
                                        "friendsubject_5": "FriendsVisitors", "buttonreturn1": "FriendsReturn"},
    "buttonsiPad": {"friend": "FriendsCount", "seekfaceplate1": "FriendsSearch", "seekfaceplate2": "FriendsResult"},
}


def export(ipa):
    out = TOOLS.parent / "assets" / "contacts"
    out.mkdir(exist_ok=True)
    with ZipFile(ipa) as archive:
        src = Sources(archive)
        # GameData.loadUserInfoFromResource: (0x7df8c) strips the 20-byte
        # signature before decoding the bundled sample user. FriendVillageUnit
        # replaces the display name with localized XIAOTULV_VILLAGE.
        strings = plistlib.loads(src.read("zh-Hans.lproj/Localizable.strings"))
        profiles = {}
        for season, member in (("summer", "xiaotulv_userinfo"), ("winter", "xiaotulv_winter_userinfo")):
            data = read_plist(archive, member, trailer_size=20)
            profile = data["$objects"][data["$top"]["root"].data]
            profiles[season] = dict(name=strings["XIAOTULV_VILLAGE"], level=profile["curLevel"],
                                    icon=profile["iconIndex"], archiveId=profile["userId"])
        profiles["strings"] = {key: strings[key] for key in ("INVITE_FRIEND_SEND_SUCCESS", "DELETE_FRIEND_TIPS")}
        (out / "FriendsResidents.json").write_text(json.dumps(profiles, ensure_ascii=False) + "\n", encoding="utf8")
        decode_texture(src.read("add.png")).save(out / "FriendRecommendAdd.png")
        for atlas, frames in ART.items():
            data = plistlib.loads(src.read(atlas + ".plist"))
            texture = (Path(atlas).parent / data["metadata"]["textureFileName"]).as_posix()
            sheet = decode_texture(src.read(texture))
            for frame, resource in frames.items():
                atlas_frame(sheet, data["frames"][frame + ".png"]).save(out / (resource + ".png"))
        scene = plistlib.loads(src.read("friendFront.plist"))
        size = tuple(int(scene["background"][key]) for key in ("stageWidth", "stageHeight"))
        assert size == (7200, 768)
        image = Image.new("RGBA", size, (74, 166, 57, 255))
        records = [r for r in scene["children"] if not r["filename"].startswith("tree8")]
        assert len(records) == 249
        cache = {}
        for record in sorted(records, key=lambda r: r["posZ"]):
            filename = record["filename"]
            if filename not in cache:
                cache[filename] = (src.find_id(Path(filename).stem) if filename.startswith("400") else src.find(filename))[0]
            sprite = cache[filename]
            assert record["scaleX"] == record["scaleY"] == 1 and record["rotation"] in (0, 180, -180)
            if record["flipX"]:
                sprite = ImageOps.mirror(sprite)
            if record["flipY"]:
                sprite = ImageOps.flip(sprite)
            if record["rotation"]:
                sprite = sprite.transpose(Image.Transpose.ROTATE_180)
            x = round(record["posX"] - sprite.width * record["anchorX"])
            y = round(size[1] - record["posY"] - sprite.height * (1 - record["anchorY"]))
            image.alpha_composite(sprite, (x, y))
        for i, x in enumerate(range(0, size[0], 1024)):
            image.crop((x, 0, min(x + 1024, size[0]), size[1])).convert("RGB").save(out / f"FriendsGround{i}.png")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    export(parser.parse_args().ipa)
