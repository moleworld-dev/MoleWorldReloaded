"""Drive a retail Windows NativeAOT player through three independent Golden Island visits."""
import argparse
from functools import cache
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

from PIL import Image
from verify_windows_native_edit import EditSession
from verify_windows_native_player import Input, demand, inject, pe_header, sha


@cache
def estate_reader():
    root = Path(__file__).resolve().parents[1]
    build = tempfile.TemporaryDirectory(prefix="MoleWorld-estate-reader-")
    source = root / "tools/import_regions/read_estate_account.cs"
    subprocess.run(["dotnet", "build", str(source), "-c", "Release", "-o", build.name],
                   cwd=root, check=True)
    return build, Path(build.name) / "MoleWorld.Client.Tests.dll", root / "assets/manor/home.json"


def read_estate(manor):
    _, reader, home_map = estate_reader()
    result = subprocess.run(["dotnet", str(reader), str(home_map), str(manor / "home.bin")],
                            check=True, capture_output=True, text=True, encoding="utf8")
    return json.loads(result.stdout)


def read_player_island(manor):
    estate = read_estate(manor)
    island = estate["Island"]
    demand(island is not None and island.get("SharedAccount") is True,
           "The active manor has no embedded, account-backed island.")
    for key in ("Coins", "Potatoes", "Experience"):
        demand(key not in island, "Duplicated island wallet in the persisted region.")
        island[key] = estate[key]
    island["ManorLevel"] = estate["Level"]
    return island


class IslandSession(EditSession):
    def check_focus(self):
        deadline = time.monotonic() + 4
        while True:
            try:
                return super().check_focus()
            except RuntimeError:
                if self.proc.poll() is not None or time.monotonic() >= deadline:
                    raise
                time.sleep(.15)

    def key(self, virtual_key):
        self.check_focus()
        for flags in (0, 2):
            event = Input()
            event.type = 1
            event.data.key.vk, event.data.key.flags = virtual_key, flags
            inject(event)
            time.sleep(.06)
        self.log("key", vk=virtual_key)
        time.sleep(.11)

    def travel(self, manor, references):
        def check(name, filename, box):
            with Image.open(references / filename) as image:
                self.capture(f"{self.phase}-{name}", image.convert("RGB"), box, 8)
        check("title", "title.png", (65, 80, 555, 240))
        self.click(512, 686)
        time.sleep(.9)
        level_bookmark = manor / "home-level.bin"
        actual_level = read_estate(manor)["Level"]
        if int.from_bytes(level_bookmark.read_bytes(),"little") < actual_level:
            check("mainland-level", "manor-level-up.png", (830, 676, 960, 732))
            for _ in range(actual_level):
                if int.from_bytes(level_bookmark.read_bytes(),"little") >= actual_level:
                    break
                self.click(893,705)
            demand(int.from_bytes(level_bookmark.read_bytes(),"little") == actual_level,"existing mainland level notices did not clear")
        self.key(ord("T"))
        check("travel", "travel.png", (12, 290, 190, 350))
        self.click(96, 433)
        check("flight", "travel-flight-confirm.png", (392, 430, 659, 488))
        self.click(447, 464)
        time.sleep(.35)


def run(publish, fixture, output, references, shop):
    output.mkdir(parents=True, exist_ok=False)
    shots = output / "screenshots"
    shots.mkdir()
    # This is the already-eligible mainland. The first island record is created by the player.
    data = output / "userdata"
    manor = data / "userdata" / "manor"
    manor.mkdir(parents=True)
    source = fixture / "userdata" / "userdata" / "manor"
    for name in ("home.bin", "home-story.bin", "home-level.bin", "profile.bin"):
        shutil.copyfile(source / name, manor / name)
    exe = publish / "MoleWorld.exe"
    demand(set(p.name for p in publish.iterdir()) == {"MoleWorld.exe", "Game.content"}, "player must contain exactly two files")
    report = dict(executable=sha(exe), content=sha(publish/"Game.content"), pe=pe_header(exe),
                  mainlandFixture=read_estate(manor), inputActions=[], islandStates={})

    def save():
        (output/"receipt.json").write_text(json.dumps(report, ensure_ascii=False, indent=2)+"\n", encoding="utf8")

    def read(when):
        state = read_player_island(manor)
        report["islandStates"][when] = {key: state[key] for key in (
            "Staff", "Hiring", "HireReady", "Potatoes", "Coins", "Experience", "MedalDates", "Story")}
        return state

    def capture(session, name, ref, box, threshold=8):
        with Image.open(references / ref) as image:
            session.capture(name, image.convert("RGB"), box, threshold)

    def recruitment(s):
        return tuple(s[k] for k in ("Staff", "Hiring", "HireReady", "Potatoes", "Coins"))

    def launch(phase):
        return IslandSession(exe, data, shots, report["inputActions"], phase)

    try:
        s = launch("land")
        try:
            demand(report["mainlandFixture"]["Island"] is None, "island fixture was not empty")
            s.travel(manor, references)
            arrival = read("firstLanding")
            demand(arrival["Story"]["Chapter"]==1 and arrival["Story"]["Line"]==0 and
                   arrival["Hiring"]==0 and "1" in arrival["MedalDates"], "first visit missed the opening or landing medal")
            s.click(604, 306)
            capture(s,"01-original-intro","golden-island-story/golden-island-story-opening.png",(122,95,864,418))
            s.key(0x27)
            s.key(0x27)
            demand(read("closingDuringDialogue")["Story"]["Line"]==2, "first process must stop at line three")
            s.modules()
        finally:
            s.close()

        s = launch("recruit")
        try:
            s.travel(manor, references)
            capture(s,"02-resumed-story","golden-island-story/golden-island-story-opening.png",(122,95,864,418))
            restored = read("resumedDialogue")
            demand(restored["Story"]["Chapter"]==1 and restored["Story"]["Line"]==2 and
                   recruitment(restored)==recruitment(arrival), "second process failed to resume the story and economy")
            for _ in range(6):
                s.key(0x27)
            demand(read("afterIntro")["Story"]["LastQuestChapter"]==1, "the eight-line opening did not finish")
            s.click(315,40)
            capture(s,"02-island-medals","island-medals/island-medals-reopened.png",(100,110,280,280))
            s.click(976,40)
            # The original new-medal notice covers the left half of the apartment roof.
            s.click(251,298)
            capture(s,"03-apartment","island-apartment/island-apartment-empty.png",(693,500,993,727))
            s.click(858,545)
            s.click(858,545)
            queue = read("queuedTwo")
            demand(queue["Hiring"]==2 and queue["Staff"]==arrival["Staff"] and queue["Potatoes"]==arrival["Potatoes"] and
                   abs(queue["HireReady"]-time.time()-21600)<10, "two free hires did not start the six-hour queue")
            s.click(766,679)
            capture(s,"04-offer-acceleration","island-apartment/island-apartment-accelerate.png",(365,339,680,488))
            s.click(612,464)
            demand(recruitment(read("cancelled"))==recruitment(queue), "cancelling changed the balance or queue")
            s.click(766,679)
            s.click(447,464)
            paid = read("paid")
            demand(paid["Staff"]==queue["Staff"]+1 and paid["Hiring"]==1 and paid["Coins"]==queue["Coins"] and
                   paid["Potatoes"]==queue["Potatoes"]-5 and paid["HireReady"]>time.time(),
                   "five shells must finish exactly one hire")
            s.capture("05-confirmed-one-hire")
            s.modules()
        finally:
            s.close()

        s = launch("reload")
        try:
            s.travel(manor, references)
            s.click(251,298)
            again = read("restoredRecruitment")
            demand(recruitment(again)==recruitment(paid) and again["Story"]==paid["Story"] and
                   again["MedalDates"]==paid["MedalDates"], "fresh process changed the hire, currency, medals or story")
            capture(s,"06-restored-apartment","island-apartment/island-apartment-restored.png",(693,505,993,727))
            if shop:
                s.click(976,49)
                s.click(650,553)
                capture(s,"07-fruit-shop","island-shops/island-shop-idle.png",(865,614,1011,743))
                s.click(938,679)
                capture(s,"08-shop-products","island-shops/island-shop-products.png",(704,11,963,89))
                s.click(800,180)
                selling = read("startedWatermelon")
                order = next(row for row in selling["Shops"] if row["Id"]==30101)
                demand(order["Product"]==30204 and abs(order["SaleReady"]-time.time()-300)<8 and
                       selling["Coins"]==again["Coins"]-50 and selling["Potatoes"]==again["Potatoes"],
                       "this fruit shop must post one five-minute, 50-coin watermelon shipment")
                report["watermelon"] = order
                s.click(650,553)
                capture(s,"09-selling-watermelon","island-shops/island-shop-selling.png",(698,346,758,407))
            s.modules()
        finally:
            s.close()
        report["passed"] = True
    finally:
        save()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ("publish", "fixture", "output", "references"):
        parser.add_argument(arg, type=Path)
    parser.add_argument("--shop", action="store_true")
    args = parser.parse_args()
    run(args.publish.resolve(), args.fixture.resolve(), args.output.resolve(), args.references.resolve(), args.shop)
