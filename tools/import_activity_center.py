"""Extract the iPad activity center pages from the original IPA."""
from pathlib import Path, PurePosixPath
import plistlib
import sys
from zipfile import ZipFile

from legacy_textures import atlas_frame, decode_texture


def export(ipa):
    target = Path(__file__).resolve().parents[1] / "assets/ui/activity-center"
    target.mkdir(exist_ok=True, parents=True)
    sheets = {
        "forecastiPad": {
            "activity_forecast_back2": "ActivityForecast", "request_code_back": "InviteBoard",
            "request_code_back2": "InviteDialog", "request_code_back3": "InviteList",
            "request_button_rule": "InviteRulesButton", "request_title_rule": "InviteRulesTitle",
            "request_title_invite": "InviteCodeTitle", "request_back_input": "InviteInput",
            "request_button_off": "InviteClose", "request_button_ok": "InviteOK", "request_button_cancel": "InviteCancel",
            "request_button_validation": "InviteVerify", "request_button_validation2": "InviteVerified",
            "request_button_arrow": "InviteArrow", "request_button_award": "InviteCollect", "request_button_award2": "InviteCollected",
            "request_button_visit": "InviteVisit",
            "action_code_back": "ActivityCodeBoard",
        },
        "ActivityCenter": {
            "action_code_edit_back": "ActivityCodeInput", "xinlang_weibo": "InviteShareWeibo", "request_weixin": "InviteShareWechat"
        },
        "commonui": {"vipgold2": "InviteShell"},
        "zh-Hans.lproj/buttons_localiPad": {
            "action_code_title": "ActivityCodeTitle", "action_code_tip": "ActivityCodeTip", "action_code_get_gift": "ActivityCodeGet"
        },
    }
    with ZipFile(ipa) as archive:
        for atlas, frames in sheets.items():
            path = PurePosixPath("Payload/MoleWorld.app", atlas + ".plist")
            info = plistlib.loads(archive.read(str(path)))
            image = decode_texture(archive.read(str(path.parent / info["metadata"]["textureFileName"])))
            for name, resource in frames.items():
                atlas_frame(image, info["frames"][name + ".png"]).save(target / (resource + ".png"), optimize=True)


if __name__ == "__main__":
    export(sys.argv[1])
