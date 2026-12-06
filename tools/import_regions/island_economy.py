"""Golden Island shop, quest and land tables in the original first-island progression."""

import struct
from import_manor import grid_point,footprint
from import_story.table_reader import read_table
from island_voyages import import_voyages
from island_daily import daily_jobs
from island_achievements import island_achievements

DECOR_TYPES = {"4", "6", "12", "14", "36"}


def club_output(archive):
    return [dict(level=int(row["vip_level"]),gold=float(row["gold_add"]),xp=float(row["exp_add"]),popularity=float(row["build_value_add"]),
                 sailSeconds=int(row["discover_time"]),sailCooldown=int(row["discover_cool_time"]))
            for row in read_table(archive, "250_1.dat")]


def import_economy(archive, src, props, names, reserved, original, spawn, output, reachable):
    # HolidayVillageLayer.setAreas (0x23B708), iPad rectangles for masks 3/7/15/31.
    walk_left = [1950, 1380, 840, 300]
    visible_left = [1950, 1380, 840, 0]
    expansions = []
    previous = set(original)
    for index in range(4):
        prop = props[31001 + index]
        available = {(x,y) for x in range(117) for y in range(47)
                     if walk_left[index] <= grid_point(x,y)[0] < 3330 and 60 <= grid_point(x,y)[1] < 1170}
        tiles = reachable(available - reserved, spawn)
        assert previous < tiles
        expansions.append(dict(id=int(prop["ID"]), level=int(prop["level"]), coins=int(prop["cost_gold"]),
                               visible=[visible_left[index],0,3540,1440], extra=sorted(tiles-previous)))
        previous = tiles
    upgrades = read_table(archive,"levelupHV.dat")
    src.sheet("building_3_1iPad.png").save(output/"GoldenIslandConstruction.png")
    buildings, products, house_levels = [], [], []
    for id in range(30101,30106):
        p = props[id]
        bitmap, source = src.object_image(id,p)
        art = f"GoldenIslandItem{id}"
        bitmap.save(output/(art+".png"))
        levels = [dict(level=int(a["level"]), house=int(a["required_restaurant_level"]),
                       coins=int(a["upgrade_gold_cost"]), seconds=int(a["time_cost"]))
                  for a in upgrades if int(a["ID"])==id]
        buildings.append(dict(id=id,name=names[id],art=art,source=source,level=int(p["level"]),
            coins=int(p["cost_gold"]),seconds=int(p["build_time"]),width=int(p["length_y"]),height=int(p["length_x"]),
            pixelsWide=bitmap.width,pixelsHigh=bitmap.height,levels=levels,
            rewardGold=int(p.get("out_gold",0)),rewardXp=int(p.get("out_exp",0)),rewardPopularity=int(p.get("build_value",0)),
            upgradeShow=bool(int(p.get("upgrade_show",0)))))
        for number, row in props.items():
            if row.get("rest_place") != str(id):
                continue
            def field(key):
                return int(row.get(key,0))
            products.append(dict(id=number,name=names[number],shop=id,level=field("level"),coins=field("cost_gold"),
                shells=field("cost_vip_gold"),seconds=field("build_time"),gold=field("out_gold"),
                xp=field("out_exp"),popularity=field("build_value")))
    for r in upgrades:
        if r["ID"] == "30002":
            def field(key):
                return int(r.get(key,0))
            house_levels.append(dict(level=field("level"),coins=field("upgrade_gold_cost"),popularity=field("required_build_value"),
                seconds=field("time_cost"),gold=field("gold_reward"),xp=field("xp_reward"),
                cooldown=field("sale_finish_time"),workers=field("mole_upper_limit_count"),
                speedupShells=field("speedup_vip_gold_cost")))
    all_quests = read_table(archive,"farmquestHV.dat")
    descriptions = {int(q["ID"]):q for q in read_table(archive,"zh-Hans.lproj/farmquest_descriptionHV.dat")}
    quests = []
    # Buildings, land, consumables and charts already have separate placement or purchase paths.
    decor_ids = {14233, 14234, 14235, 14930, 14931, 14932, 14937, 22012, 31171, 32021}
    decor_ids.update(ident for ident, prop in props.items()
                     if prop.get("shop_type") in ("1", "2") and prop["type"] in DECOR_TYPES)
    for r in all_quests:
        n = int(r["ID"])
        if n >= 3:
            kind=next((k[4:] for k in r if k.startswith("req_")),"special")
            targets,count=[],0
            if kind != "special":
                ids,amount=r["req_"+kind].split("/")
                targets=list(map(int,ids.split(";")))
                count=int(amount)
            if kind in ("own","building"):
                decor_ids.update(i for i in targets if props[i]["type"] in ("4","14","36"))
            quests.append(dict(id=n,title=descriptions[n]["title"],tip=descriptions[n]["take_tips"],
                kind=kind,targets=targets,count=count,
                xp=int(r.get("rew_exp",0)),potatoes=int(r.get("rew_potato",0)),popularity=int(r.get("rew_buildvalue",0))))
    daily = daily_jobs(archive)
    achievements = island_achievements(archive)
    for medal in achievements:
        if medal["type"] in (16, 64):
            decor_ids.update(medal["targets"])
    for job in daily:
        if job["kind"] in ("own", "building"):
            decor_ids.update(job["targets"])
    voyages=import_voyages(archive,src,props,names,output,decor_ids)
    decor=[]
    for id in sorted(decor_ids):
        row=props[id]
        bitmap,source=src.object_image(id,row)
        art=f"GoldenIslandDecor{id}"
        bitmap.save(output/(art+".png"))
        def field(key):
            return int(row.get(key,0))
        # Six rows have no lengths. A single anchor tile gives each a valid placement and edit target.
        decoration = dict(id=id,name=names[id],art=art,source=source,level=field("level"),store="shop_type" in row,
            coins=field("cost_gold"),shells=field("cost_vip_gold"),width=max(1,field("length_y")),height=max(1,field("length_x")),
            pixelsWide=bitmap.width,pixelsHigh=bitmap.height,kind=field("type"),xp=field("out_exp"),popularity=field("build_value"),
            storeAble=field("store_able"),destroyable=bool(field("destroyable")),limit=field("limit_count"))
        optional_fields = {
            "buildSeconds": "build_time", "cooldownSeconds": "use_cool_down", "outputXp": "update_out_exp",
            "outputCoins": "update_out_gold", "outputPopularity": "update_build_value", "restPlace": "rest_place",
            "vipOnly": "vip_only", "gameId": "game_id", "accelerateSecondsPerShell": "accelerate_seconds_per_super_potato",
            "rewardCoins": "out_gold", "affectType": "affect_type", "dayNightTag": "day_night_tag",
        }
        decoration.update({name: field(source) for name, source in optional_fields.items() if field(source)})
        decoration.update({name: True for name, source in (("needsWorker", "need_farmer_to_build"), ("upgradeShow", "upgrade_show"))
                           if field(source)})
        if row.get("music"):
            decoration["music"] = row["music"]
        decor.append(decoration)
    # NewScenePorter.inRectOfAquaticAreaOrNot: @ 0x26B83C accepts native {column,line}.
    binary=src.read("MoleWorld")
    rects=[struct.unpack_from("<4f",binary,0xB3B678-0x4000+i*16) for i in range(26)]
    water=set()
    for x in range(117):
        col=x-46
        for y in range(47):
            if not any(l<=col<l+w and t<=y<t+h for l,t,w,h in rects):
                continue
            if col < -22 and y>30 and 29+(-22-col)//2 < y <=34+(-22-col)//2:
                continue
            water.add((x,y))
    ship_cells=set(footprint(16,37,8,5))
    ship=[]
    for key,name in (("34001_1","GoldenIslandWreck"),("34001","GoldenIslandShip")):
        bitmap,source,(dx,dy)=src.action_still(key)
        bitmap.save(output/(name+".png"))
        cx,cy=grid_point(16,37)
        ship.append(dict(art=name,x=cx+dx,y=cy+15+dy,w=bitmap.width,h=bitmap.height,source=source))
    return dict(expansions=expansions,buildings=buildings,products=products,house=house_levels,quests=quests,
                decor=decor,daily=daily,achievements=achievements,water=sorted(water-ship_cells),ship=ship,voyages=voyages,
                hireSeconds=int(props[30001]["build_time"]),hireShellPeriod=int(props[30001]["accelerate_seconds_per_super_potato"]),
                clubOutput=club_output(archive))
