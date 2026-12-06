"""Check Bu Lan's house in the published Windows player, using earned island fixtures."""
import argparse
import ctypes
import json
from pathlib import Path
import shutil
import time

from PIL import Image, ImageChops, ImageStat
from verify_windows_native_island import IslandSession, read_estate, read_player_island
from verify_windows_native_player import demand, pe_header, sha


def run(player, fixture, earned, output, references, package):
    files = json.loads(package.read_text(encoding="utf-8-sig"))
    exe = player / "MoleWorld.exe"
    demand(set(path.name for path in player.iterdir()) == {"MoleWorld.exe","Game.content"}, "Expected a two-file extracted player.")
    demand(files["files"]["MoleWorld.exe"]["sha256"] == sha(exe) and
           files["files"]["Game.content"]["sha256"] == sha(player/"Game.content"), "Player differs from its release receipt.")
    demand(sha(exe) != "a114dece54345bd1a002394d387bcd38b68e5389acae83b70acb6bb224a33f23",
           "The 829 player predates the restaurant window.")
    output.mkdir(parents=True,exist_ok=False)
    shots = output/"screenshots"
    shots.mkdir()
    report = dict(package=files["archive"], manifest=files["sourceManifestSha256"], executable=sha(exe),
                  content=sha(player/"Game.content"), pe=pe_header(exe), inputActions=[], states={},
                  earnedFixture=(earned/"earned.txt").read_text(encoding="utf8").strip())
    source = fixture/"userdata"/"userdata"/"manor"
    map_file = Path(__file__).resolve().parents[1]/"assets/regions/golden-island/GoldenIslandMap.json"
    rates = {row["level"]: row for row in json.loads(map_file.read_text(encoding="utf8"))["economy"]["clubOutput"]}
    tracked = ("Coins","Experience","Popularity","Potatoes","HasCollected","HouseReady","HouseLevel",
               "HouseUpgradeReady","MedalDates")

    def prepare(name, island_name):
        profile = output/name
        manor = profile/"userdata"/"manor"
        manor.mkdir(parents=True)
        for path in ("home.bin","home-story.bin","home-level.bin","profile.bin"):
            shutil.copyfile(source/path, manor/path)
        demand(read_estate(manor)["Island"] is None, "The migration input must start with a pre-island home.")
        # Historical earned progress is imported by the retail player on its first mainland entry.
        shutil.copyfile(earned/island_name, manor/"golden-island.json")
        report.setdefault("inputIslandHashes",{})[name] = sha(earned/island_name)
        return profile

    def read(profile, step):
        state=read_player_island(profile/"userdata"/"manor")
        report["states"][step]={k:state[k] for k in tracked}
        return state

    def same(a,b):
        return all(a[k] == b[k] for k in tracked)

    def expected_yield(baseline, coins, xp):
        rate = rates.get(min(6, baseline["ManorLevel"] // 5), {})
        def product(amount, key):
            factor = ctypes.c_float(rate.get(key, 1)).value
            return int(ctypes.c_float(amount * factor).value)
        return product(coins, "gold"), product(xp, "xp")

    def cap(s,name,frame,box,tolerance=8):
        with Image.open(references/"island-restaurant"/f"island-restaurant-{frame}.png") as image:
            s.capture(name,image.convert("RGB"),box,tolerance)

    def flag(s,name,frame):
        cap(s,name,frame,(432,70,709,195))
        box=(557,24,588,49)
        with Image.open(references/"island-restaurant"/f"island-restaurant-{frame}.png") as source_ref:
            reference=source_ref.convert("RGB").crop(box)
        with Image.open(shots/(name+".png")) as screen:
            rgb=screen.convert("RGB")
            # The native map bobs the icon up to three pixels while the house stays fixed.
            error=min(sum(ImageStat.Stat(ImageChops.difference(reference,rgb.crop(
                (box[0],box[1]+dy,box[2],box[3]+dy)))).mean)/3 for dy in range(-4,5))
        demand(error<16,f"Original {frame} icon at the roof did not match: {error:.2f}")
        s.log("map-flag-pixels",frame=frame,meanRgbDifference=error,threshold=16)

    def launch(profile,phase):
        return IslandSession(exe,profile,shots,report["inputActions"],phase)

    def enter(s,profile):
        s.travel(profile/"userdata"/"manor",references)

    try:
        profile=prepare("first-island","golden-island.json")
        s=launch(profile,"flags")
        try:
            enter(s,profile)
            before=read(profile,"earnedFirstHouse")
            demand(not before["HasCollected"] and before["HouseLevel"]==1 and before["Popularity"]>=160_000 and
                   before["Potatoes"]>=24 and "2" not in before["MedalDates"],"Incorrect migrated first-house fixture.")
            house_beans, house_xp = expected_yield(before, 1000, 2000)
            flag(s,"01-original-house-and-xp-flag","reward-flag")
            s.click(572,35)
            paid=read(profile,"firstFlagPaid")
            demand(paid["HasCollected"] and paid["Coins"]==before["Coins"]+house_beans and
                   paid["Experience"]==before["Experience"]+house_xp+600 and abs(paid["HouseReady"]-time.time()-43200)<8 and
                   paid["Story"]["Chapter"]==2,"Grade-one member yield, task-one XP, twelve-hour timer or chapter gate failed.")
            for _ in range(4):
                s.key(0x27)
            flag(s,"02-upgrade-hammer-flag","upgrade-flag")
            s.click(572,35)
            cap(s,"03-first-house-detail","eligible",(779,662,917,741))
            demand(same(paid,read(profile,"flagOpenedDetails")),"The upgrade flag paid a second harvest.")
            s.click(847,699)
            cap(s,"04-upgrade-2000","quote",(370,338,654,485))
            s.click(612,464)
            demand(same(paid,read(profile,"cancelledUpgrade")),"Declining an upgrade changed house state.")
            s.click(847,699)
            s.click(447,464)
            building=read(profile,"building")
            demand(building["HouseLevel"]==1 and abs(building["HouseUpgradeReady"]-time.time()-86400)<8 and
                   building["Coins"]==paid["Coins"]-2000 and building["Potatoes"]==paid["Potatoes"] and
                   building["Popularity"]==paid["Popularity"],"A 24-hour upgrade must charge 2,000 coins once.")
            cap(s,"05-24-hour-building","upgrading",(708,649,1005,739))
            s.modules()
        finally:
            s.close()

        s=launch(profile,"speed")
        try:
            enter(s,profile)
            demand(same(building,read(profile,"resumedBuilding")),"The construction deadline or economy changed on relaunch.")
            s.click(570,164)
            cap(s,"06-resumed-building","upgrading",(708,649,1005,739))
            s.click(776,699)
            cap(s,"07-speed-confirm","speed-quote",(383,436,656,485))
            s.click(612,464)
            demand(same(building,read(profile,"cancelledSpeed")),"Declining acceleration changed the deadline or currencies.")
            s.click(776,699)
            s.click(447,464)
            done=read(profile,"completedUpgrade")
            demand(done["HouseLevel"]==2 and done["HouseUpgradeReady"]==0 and
                   set(done["MedalDates"])-set(building["MedalDates"])=={"2"} and
                   done["Potatoes"]==building["Potatoes"]-24+1 and done["Coins"]==building["Coins"]+1000 and
                   done["Experience"]==building["Experience"]+500 and done["Popularity"]==building["Popularity"]+1000 and
                   abs(done["HouseReady"]-time.time()-43200)<8,
                   "Instant upgrade, 24 shells, level-two medal reward or next harvest is incorrect.")
            s.capture("08-completed-level-two")
            s.modules()
        finally:
            s.close()

        s=launch(profile,"restart")
        try:
            enter(s,profile)
            s.click(570,164)
            demand(same(done,read(profile,"restoredLevelTwo")),"Reopening the house repeated the medal or harvest.")
            cap(s,"09-reloaded-level-two","level-two",(753,163,947,317))
            s.modules()
        finally:
            s.close()

        mature=prepare("second-island","level-two-ready.json")
        s=launch(mature,"income")
        try:
            enter(s,mature)
            start2=read(mature,"earnedMatureLevelTwo")
            house_beans, house_xp = expected_yield(start2, 2000, 4000)
            s.click(570,164)
            paid2=read(mature,"levelTwoIncome")
            demand(paid2["Coins"]==start2["Coins"]+house_beans and paid2["Experience"]==start2["Experience"]+house_xp and
                   paid2["Potatoes"]==start2["Potatoes"] and paid2["MedalDates"]==start2["MedalDates"] and
                   abs(paid2["HouseReady"]-time.time()-43200)<8,"Touching the mature house did not pay its grade-two VIP income.")
            cap(s,"10-mature-house-income","income",(754,163,945,318))
            s.click(979,44)
            s.click(570,164)
            demand(same(paid2,read(mature,"sameBodySecondTouch")),"A second house touch paid the completed interval twice.")
            s.modules()
        finally:
            s.close()
        report["passed"]=True
    finally:
        (output/"receipt.json").write_text(json.dumps(report,ensure_ascii=False,indent=2)+"\n",encoding="utf8")


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ("player","fixture","earned","output","references","package"):
        parser.add_argument(name,type=Path)
    run(**{name:path.resolve() for name,path in vars(parser.parse_args()).items()})
