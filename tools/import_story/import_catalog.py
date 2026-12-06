"""Import the main manor's original economic data for the offline simulation."""

import argparse
import json
from pathlib import Path
from zipfile import ZipFile

from table_reader import read_plist, read_table


ITEM_NUMBERS = {
    "type": "type", "level": "level", "shopType": "shop_type", "shopSubType": "shop_sub_type",
    "costGold": "cost_gold", "costVipGold": "cost_vip_gold", "buildSeconds": "build_time",
    "wiltSeconds": "wilt_time", "rewardGold": "out_gold", "rewardExperience": "out_exp",
    "sizeX": "length_x", "sizeY": "length_y",
}


def number(row, key):
    return int(str(row.get(key, "")).strip() or "0")


def catalog(archive: ZipFile) -> dict:
    descriptions = {
        row["ID"]: row for row in read_table(archive, "zh-Hans.lproj/property_description.dat")
    }
    items = []
    for row in read_table(archive, "property.dat"):
        desc = descriptions.get(row["ID"], {})
        items.append({
            "id": int(row["ID"]), "name": desc.get("name", ""), "description": desc.get("description", ""),
            **{target: number(row, key) for target, key in ITEM_NUMBERS.items()},
            # Preserve original strings (including blank or absent prices) for availability rules.
            "fields": row,
        })

    quest_descriptions = {
        row["ID"]: row for row in read_table(archive, "zh-Hans.lproj/farmquest_description.dat")
    }
    quests = []
    required_level = 0
    for row in read_table(archive, "farmquest.dat"):
        # GameData.loadQuest (0x70D20) carries the previous tier across omitted take_level fields.
        required_level = number(row, "take_level") or required_level
        quests.append({
            "id": int(row["ID"]), "title": quest_descriptions[row["ID"]].get("title", ""),
            "npc": row.get("npc", ""), "takeLevel": required_level,
            "story": number(row, "story"), "experience": number(row, "rew_exp"),
            "bonusCurrency": number(row, "rew_potato"),
            "requirements": {k: v for k, v in row.items() if k.startswith("req_")}, "fields": row,
        })
    # A few required, priced decorations have no store shelf in this IPA. Expose
    # them as local orders when the first original quest requesting them is reached.
    by_id = {item["id"]: item for item in items}
    for quest in quests:
        for kind, rule in quest["requirements"].items():
            if kind not in ("req_own", "req_building"):
                continue
            for value in rule.partition("/")[0].split(";"):
                item = by_id.get(int(value))
                if item and not item["shopType"] and item["type"] in (4, 14) and item["costGold"] > 0:
                    item.setdefault("firstOrderQuest", quest["id"])
    xp = read_plist(archive, "114_0.dat")
    return {
        "format": 1, "items": items, "quests": quests,
        "experienceThresholds": [xp[f"level{n}"] for n in range(1, len(xp) + 1)],
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("--out", type=Path, default=Path(__file__).resolve().parents[2] /
                        "src/MoleWorld.Simulation/Data/ManorCatalog.json")
    args = parser.parse_args()
    with ZipFile(args.ipa) as archive:
        result = catalog(archive)
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps(result, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
    print(f"{len(result['items'])} objects, {len(result['quests'])} quests, "
          f"{len(result['experienceThresholds'])} level thresholds")
