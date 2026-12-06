"""Play the real Windows release using a separate copy of the D3D11 lake fixture."""
import argparse
import json
from pathlib import Path
import shutil
import time

from PIL import Image
from verify_windows_native_edit import EditSession
from verify_windows_native_player import pe_header, sha, snapshot_home


def run(publish, fixture, output, references):
    output.mkdir(parents=True, exist_ok=False)
    shots = output / "screenshots"
    shots.mkdir()
    data = output / "userdata"
    shutil.copytree(fixture / "userdata", data)
    center = tuple(map(int, (fixture / "arcade-pond.txt").read_text().split(",")))
    exe = publish / "MoleWorld.exe"
    actions = []
    before = snapshot_home(data)
    evidence = dict(executable=sha(exe), pe=pe_header(exe), content=sha(publish / "Game.content"),
                    before=before, inputActions=actions)
    session = EditSession(exe, data, shots, actions, "lake")
    try:
        session.click(512, 686)
        time.sleep(.6)
        session.click(*center)
        with Image.open(references / "arcade-rooms/lake-ready.png") as board:
            session.capture("01-lake-room", board.convert("RGB"), (721, 56, 984, 690), 5)
        session.click(854, 657)
        with Image.open(references / "fishing-native/fishing-instructions.png") as start:
            session.capture("02-lake-instructions", start.convert("RGB"), (48, 30, 841, 644), 6)
        session.click(902, 629)
        time.sleep(.5)
        session.click(38, 38)
        with Image.open(references / "fishing-native/fishing-pause.png") as pause:
            session.capture("03-lake-paused", pause.convert("RGB"), (375, 310, 661, 467), 7)
        session.click(432, 459)
        session.click(480, 625)
        session.capture("04-lake-cast")
        session.click(38, 38)
        session.click(592, 459)
        time.sleep(.5)
        session.click(*center)
        with Image.open(shots / "01-lake-room.png") as ready:
            session.capture("05-ready-after-exit", ready.convert("RGB"), (782, 632, 925, 681), 2)
        session.modules()
    finally:
        session.close()
    after = snapshot_home(data)
    evidence["after"] = after
    if (before["experience"], before["coins"]) != (after["experience"], after["coins"]):
        raise RuntimeError("An interrupted round changed the player's XP or coins.")
    (output / "receipt.json").write_text(json.dumps(evidence, ensure_ascii=False, indent=2) + "\n", encoding="utf8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("publish", "fixture", "output", "references"):
        parser.add_argument(name, type=Path)
    run(**vars(parser.parse_args()))
