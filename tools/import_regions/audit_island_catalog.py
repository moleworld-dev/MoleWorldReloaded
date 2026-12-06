"""Check every 5.5.0 Golden Island shop row against the generated game resources."""

import argparse
from collections import Counter
from hashlib import file_digest, sha256
import json
from pathlib import Path
import plistlib
from zipfile import ZipFile

from PIL import Image

from import_golden_island import ROOT, Sources, read_table
from import_island_store import OFFLINE_GROUPS

ASSETS = ROOT / "assets"


def load(path):
    return json.loads((ASSETS / path).read_bytes())


def compare(actual, original, fields):
    for name, field in fields.items():
        assert int(actual.get(name, 0)) == int(original.get(field, 0)), (original["ID"], field)


def audit(ipa):
    catalog = load("regions/island-store/IslandStoreCatalog.json")
    economy = load("regions/golden-island/GoldenIslandMap.json")["economy"]
    motions = load("regions/golden-island/IslandDecorMotion.json")
    sounds = load("farm_audio/FarmObjectTouchSounds.json")
    resources = {row["id"]: row["source"] for row in load("main.pack.json")["resources"]}
    offers = {row["id"]: row for row in catalog["offers"]}
    placements = {row["id"]: row for k in ("buildings", "decor") for row in economy[k]}
    listings = {row["id"]: k for k in ("expansions", "buildings", "decor") for row in economy[k]}
    listings.update({row["id"]: "map fragment" for row in economy["voyages"]["fragments"] if row["store"]})

    with ZipFile(ipa) as archive, Image.open(ASSETS / resources["IslandStoreOffers"]) as atlas:
        source = Sources(archive)
        for page in ("hv_store1iPad", "hv_store2iPad", "hv_goodsiPad"):
            source.frames[page] = plistlib.loads(source.read(page + ".plist"))
        originals = read_table(archive, "propertyHV.dat")
        rows = [row for row in originals if row.get("shop_type") in ("1", "2", "3")]
        assert len(rows) == len(catalog["offers"]) == len(offers) == 472
        assert [int(row["ID"]) for row in rows] == list(offers)
        assert {int(row["ID"]) for row in originals if row.get("shop_type") == "8"} == {
            item["id"] for item in economy["products"]
        }
        names = {row["ID"]: row for row in read_table(archive, "zh-Hans.lproj/property_descriptionHV.dat")}
        report = []
        for original in rows:
            key = original["ID"]
            ident = int(key)
            offer = offers[ident]
            assert offer["name"] == names[key]["name"] and offer["description"] == names[key].get("description", ""), ident
            compare(offer, original, dict(shopType="shop_type", shopSubType="shop_sub_type", kind="type", level="level",
                                          coins="cost_gold", shells="cost_vip_gold", duration="wilt_time", gold="out_gold",
                                          xp="out_exp", required="req_id", vipOnly="vip_only"))
            group, subgroup = offer["shopType"], offer["shopSubType"]
            expected_shelf = 4 if group == 3 else OFFLINE_GROUPS.get(ident, 6 * group - 2 + subgroup)
            assert offer["group"] == expected_shelf and offer["featured"] == bool(int(original.get("store_able", 0)) & 2), ident
            assert offer.get("groupSource") == ("offline" if ident in OFFLINE_GROUPS else None), ident

            path = listings.get(ident)
            if path is None:
                path = {25: "currency", 28: "card"}[offer["kind"]]
            image, location = source.object_image(ident, original)
            assert location == offer["source"], ident
            if offer["art"]:
                assert placements[ident]["art"] == offer["art"], ident
                with Image.open(ASSETS / resources[offer["art"]]) as exported:
                    stored = exported.convert("RGBA")
            else:
                x, y, w, h = catalog["frames"][key]
                stored = atlas.crop((x, y, x + w, y + h))
            assert image.size == stored.size and image.tobytes() == stored.tobytes(), ident

            raw_size = [int(original.get(field, 0)) for field in ("length_y", "length_x")]
            entry = dict(id=ident, name=offer["name"], kind=offer["kind"], purchase=path, shelf=offer["group"],
                         originalShop=[group, subgroup], level=offer["level"], coins=offer["coins"], shells=offer["shells"],
                         originalSize=raw_size, originalImage=location, pixelSha256=sha256(stored.tobytes()).hexdigest())
            if offer.get("groupSource"):
                entry["shelfSource"] = offer["groupSource"]
            if path == "decor":
                decoration = placements[ident]
                compare(decoration, original, dict(kind="type", level="level", coins="cost_gold", shells="cost_vip_gold",
                        xp="out_exp", popularity="build_value", rewardCoins="out_gold", restPlace="rest_place", gameId="game_id",
                        affectType="affect_type", vipOnly="vip_only", dayNightTag="day_night_tag", upgradeShow="upgrade_show",
                        cooldownSeconds="use_cool_down", outputXp="update_out_exp", outputCoins="update_out_gold",
                        outputPopularity="update_build_value", buildSeconds="build_time", needsWorker="need_farmer_to_build",
                        accelerateSecondsPerShell="accelerate_seconds_per_super_potato", storeAble="store_able",
                        destroyable="destroyable", limit="limit_count"))
                assert decoration["store"] and decoration.get("music") == original.get("music"), ident
                entry["size"] = [decoration["width"], decoration["height"]]
                assert entry["size"] == [max(1, size) for size in raw_size], ident
                if 0 in raw_size:
                    entry["sizeSource"] = "offline"
            elif path == "buildings":
                compare(placements[ident], original, dict(level="level", coins="cost_gold", seconds="build_time",
                        upgradeShow="upgrade_show", rewardGold="out_gold", rewardXp="out_exp", rewardPopularity="build_value"))
                assert [placements[ident]["width"], placements[ident]["height"]] == raw_size, ident
            if key in motions:
                binding = motions[key]
                assert (ASSETS / resources[binding["sheet"]]).is_file(), ident
                actions = load(resources[binding["metadata"]])["actions"]
                assert actions[binding["action"]] and ("touchAction" not in binding or actions[binding["touchAction"]]), ident
                entry["motion"] = binding
            if original.get("music"):
                sound = sounds[original["music"]]
                assert (ASSETS / resources[sound]).is_file(), ident
                entry["sound"] = sound
            report.append(entry)

    with ipa.open("rb") as stream:
        digest = file_digest(stream, "sha256").hexdigest()
    return dict(ipaSha256=digest, count=len(report), byPurchase=dict(Counter(row["purchase"] for row in report)), offers=report)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ipa", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    result = audit(args.ipa)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"{result['count']} original Golden Island offers verified in {args.output}")
