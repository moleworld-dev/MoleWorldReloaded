"""Restore the original DiscoveryShip charts, per-crew reward pools and cafe board."""

import plistlib
import json
import re
import struct

from import_story.table_reader import read_table
from legacy_textures import atlas_frame


def import_voyages(archive,src,props,names,output,decor_ids):
    locale="zh-Hans.lproj/"
    localized=plistlib.loads(src.read(locale+"hv_buttons_localiPad.plist"))
    sheet=src.sheet(locale+localized["metadata"]["textureFileName"])
    prices=struct.unpack_from("<4d",src.read("MoleWorld"),0x90B900-0x4000)
    maps=[]
    for id,name,frame in [(801,"树海","treeOcean"),(802,"沙原","sandGarden"),(803,"火山","volCano")]:
        art=f"GoldenIslandChart{id}"
        atlas_frame(sheet,localized["frames"][f"discover_{frame}.png"]).save(output/(art+".png"))
        start=31005+4*(id-802)
        maps.append(dict(id=id,name=name,art=art,fragments=[] if id==801 else list(range(start,start+4))))
    pools=[]
    for r in read_table(archive,"240_0.dat"):
        map_id,crew=int(r["ID"]),int(r["molenumber"])
        fixed={701:"rew_gold",702:"rew_exp",703:"rew_build_value",704:"rew_vip_gold"}
        rewards=[]
        # loadDiscoverRewardWithFileName: parses ';' records and NSString.intValue on the weight.
        # Thus the literal "14218/20.14220/10;" in 802/1 awards 14218 with weight 20.
        for entry in r["rewards"].strip(";").split(";"):
            oid,weight=re.match(r"^(\d+)/(\d+)",entry).groups()
            oid=int(oid)
            rewards.append(dict(id=oid,weight=int(weight),count=int(r.get(fixed[oid],0)) if oid in fixed else 1))
            if oid not in fixed:
                decor_ids.add(oid)
        # VCVT.F32.F64 (0x366F98) rounds to float before VCVT.S32.F32 truncates.
        fare=struct.unpack("<f",struct.pack("<f",prices[map_id-801]*(crew+6.5)*300))[0]
        pools.append(dict(map=map_id,crew=crew,coins=int(fare) if crew<4 else 0,
                          shells=8 if crew==4 else 0,rewards=rewards))
    cafe=[]
    descriptions={int(x["ID"]):x for x in read_table(archive,locale+"cafeQuest_descriptionHV.dat")}
    for r in read_table(archive,"cafeQuestHV.dat"):
        n=int(r["ID"]);kind=next(k[4:] for k in r if k.startswith("req_"))
        target,amount=map(int,r["req_"+kind].split("/"))
        if kind=="own":decor_ids.add(target)
        cafe.append(dict(id=n,tip=descriptions[n]["take_tips"],kind=kind,target=target,count=amount,
            gold=int(r.get("rew_potato",0)),xp=int(r.get("rew_exp",0)),fragment=int(r.get("rew_object",0))))
    fragments=[dict(id=i,name=names[i],shells=int(props[i]["cost_vip_gold"]),store="shop_type" in props[i])
               for i in range(31005,31013)]
    ship="34001_asprite"
    modules,frames,actions=src.animation(ship)
    src.sheet(ship+"iPad.png").save(output/"GoldenIslandShipSheet.png")
    (output/"GoldenIslandShipMotion.json").write_text(json.dumps(dict(tickRate=24,modules=modules,frames=frames,
        actions=actions,grounds=[[0,0] for _ in actions]),separators=(",",":"))+"\n",encoding="utf8")
    return dict(maps=maps,pools=pools,cafe=cafe,fragments=fragments,seconds=10800,cooldown=43200)
