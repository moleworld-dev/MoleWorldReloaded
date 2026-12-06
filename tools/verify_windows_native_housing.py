"""Remodel a house in the released Windows NativeAOT executable and reopen its saved estate."""
import argparse
import json
from pathlib import Path
import shutil
import time

from PIL import Image, ImageChops, ImageStat
from verify_windows_native_edit import EditSession
from verify_windows_native_player import demand, pe_header, sha, snapshot_home


def verify_house_frame(screen_path, manor_assets):
    entry = json.loads((manor_assets / "shop-art.json").read_text(encoding="utf8"))["items"]["5010"]["variants"]["3"]
    x, y, w, h = (entry[key] for key in ("x", "y", "w", "h"))
    with Image.open(manor_assets / entry["image"]) as atlas:
        house = atlas.crop((x, y, x + w, y + h)).convert("RGBA")
    left, top = 854 - w // 2, 234 - h // 2
    with Image.open(screen_path) as screenshot:
        image = screenshot.convert("RGB").crop((left, top, left + w, top + h))
    opaque = house.getchannel("A").point(lambda alpha: 255 if alpha == 255 else 0)
    difference = ImageStat.Stat(ImageChops.difference(image, house.convert("RGB")), opaque)
    mean = sum(difference.mean) / 3
    demand(mean < 8, "restored house differs from its original grade-three 5010 frame")
    return dict(design=5010, grade=3, atlas=entry, opaquePixels=difference.count[0], meanRgbDifference=mean)


def run(publish, fixture, output, references):
    output.mkdir(parents=True, exist_ok=False)
    shots = output / "screenshots"
    shots.mkdir()
    data = output / "userdata"
    shutil.copytree(fixture / "userdata", data)
    center = tuple(map(int, (fixture / "house-screen.txt").read_text().split(",")))
    exe = publish / "MoleWorld.exe"
    actions = []
    before = snapshot_home(data)
    activity = EditSession(exe, data, shots, actions, "remodel")
    try:
        activity.click(512, 686)
        time.sleep(.6)
        activity.click(*center)
        activity.click(854, 717)
        with Image.open(references / "housing-remodel-list.png") as image:
            activity.capture("remodel-list", image.convert("RGB"), (818, 5, 960, 90), 4)
        activity.click(917, 197)
        with Image.open(references / "housing-shell-confirmation.png") as image:
            activity.capture("confirm-shells", image.convert("RGB"), (383, 432, 674, 488), 4)
        activity.click(613, 464)
        activity.click(917, 197)
        activity.click(446, 464)
        time.sleep(.5)
        activity.modules()
    finally:
        activity.close()
    after = snapshot_home(data)
    demand(after["experience"] == before["experience"] + 200 and after["shells"] == before["shells"] - 4 and
           after["coins"] == before["coins"], "remodel must charge four shells once and award 200 XP")
    activity = EditSession(exe, data, shots, actions, "reload")
    try:
        activity.click(512, 686)
        time.sleep(.6)
        activity.click(*center)
        activity.capture("new-house-on-reload")
        activity.modules()
    finally:
        activity.close()
    restored = snapshot_home(data)
    demand(all(restored[k] == after[k] for k in ("experience", "coins", "shells")), "restart changed the remodel receipt")
    art = verify_house_frame(shots / "new-house-on-reload.png", Path(__file__).resolve().parents[1] / "assets/manor")
    report = dict(executable=sha(exe), pe=pe_header(exe), content=sha(publish / "Game.content"), restoredHouse=art,
                  before=before, after=after, restored=restored, inputActions=actions)
    (output / "receipt.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("publish", "fixture", "output", "references"):
        parser.add_argument(name, type=Path)
    run(**vars(parser.parse_args()))
