"""Extract UI frames used by the retail iPad quest and activity layers."""

import argparse
from pathlib import Path
import plistlib
from zipfile import ZipFile

from legacy_textures import atlas_frame, decode_texture


FRAMES = {
    "zh-Hans.lproj/buttons_localiPad": {
        "buttonconfirm1": "QuestConfirm", "buttonsendnow1": "QuestDispatch", "buttonlater1": "QuestLater",
        "buttonSkipQuest": "QuestSkip", "daily_sign_button": "QuestSignButton",
        "join_in_activity_button": "QuestJoinActivity", "month_icon": "QuestMonth",
        "has_sign": "QuestSigned", "patch_sign_200": "QuestPatch200", "patch_sign_400": "QuestPatch400",
        "patch_sign_800": "QuestPatch800",
        **{f"patch_sign_{n}_shells": f"QuestPatchShell{n}" for n in range(2, 13, 2)},
        "no_have_patch": "QuestPatchExhausted", "get_reward_button": "QuestMonthReward",
        "get_reward_button_gray": "QuestMonthRewardUnavailable",
        "goto_exchange": "StampExchangeOpen",
    },
    "commonui": {"xp": "QuestXp", "vipgold": "QuestShell", "buttonclose1": "QuestClose"},
    "ActivityCenter": {
        "menu_back_normal": "QuestPatchBack", "select_back": "QuestDateSelection",
        "activity_bulletin_back": "QuestBulletin", "activity_item_back": "QuestActivityRow",
        "select_item_back": "QuestActivitySelected", "action_page_left": "QuestPageArrow",
        "daily_sign_exchange_back": "StampExchangeBoard", "exchange_back": "StampExchangeSlot",
        "unexchange_back": "StampExchangeDisabled", "return_button": "StampExchangeReturn",
    },
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    args = parser.parse_args()
    output = Path(__file__).resolve().parents[1] / "assets/ui/quests"
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(args.ipa) as ipa:
        for name, file in {"QuestDaysDigits": "days_num_map.png", "QuestMonthDigits": "month_num_map.png"}.items():
            (output / (name + ".png")).write_bytes(ipa.read("Payload/MoleWorld.app/" + file))
        for atlas, frames in FRAMES.items():
            root = "Payload/MoleWorld.app/" + atlas
            entries = plistlib.loads(ipa.read(root + ".plist"))["frames"]
            sheet = decode_texture(ipa.read(root + ".pvr.ccz"))
            for key, name in frames.items():
                atlas_frame(sheet, entries[key + ".png"]).save(output / (name + ".png"), optimize=True)


if __name__ == "__main__":
    main()
