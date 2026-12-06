"""Resolve original manor catalogue art, pack additional frames, and retain missing references."""

from collections import Counter
import hashlib
import json
from pathlib import Path
import plistlib
import shutil
from zipfile import ZipFile

from PIL import Image

STAGES = ("sprout", "watered", "growing", "mature", "withered")
EXTRA_ATLASES = ("cropsuiiPhone-hd", "cropsuiiPhone", "couponsiPad", "hv_store1iPad", "hv_store2iPad",
                 "hv_goodsiPad", "scenesShareStore2iPhone")


class AtlasPages:
    """Share frames across all references. Descriptor dictionaries are filled during packing."""

    def __init__(self):
        self.frames = {}

    def put(self, image):
        identity = (image.size, hashlib.sha256(image.tobytes()).digest())
        if identity not in self.frames:
            self.frames[identity] = (image, {})
        return self.frames[identity][1]

    def save(self, output, stem="atlas"):
        if not self.frames:
            return
        limit = 1024
        pages = []
        sprites = sorted(self.frames.values(), key=lambda p: (-p[0].height, -p[0].width))
        for pic, desc in sprites:
            w, h = pic.size
            width, height = w+2,h+2
            if max(width,height)>limit:
                raise ValueError(f"Catalogue frame too large: {w}x{h}")
            slot = None
            for idx, shelves in enumerate(pages):
                for shelf in shelves:
                    if shelf[2]+width<=limit and height<=shelf[1]:
                        slot = idx,shelf
                        break
                if slot:
                    break
                next_y = shelves[-1][0]+shelves[-1][1]
                if next_y+height<=limit:
                    shelf = [next_y,height,0]
                    shelves.append(shelf)
                    slot = idx,shelf
                    break
            if slot is None:
                shelf = [0,height,0]
                pages.append([shelf])
                slot = len(pages)-1,shelf
            idx,shelf = slot
            desc.update(image=f"shop/{stem}-{idx:02d}.png",x=shelf[2]+1,y=shelf[0]+1,w=w,h=h)
            shelf[2] += width
        (output / "shop").mkdir(exist_ok=True)
        by_page = {}
        for pic,desc in sprites:
            by_page.setdefault(desc["image"],[]).append((pic,desc))
        for file,frames in by_page.items():
            page = Image.new("RGBA", (max(r["x"]+r["w"]+1 for _,r in frames),
                                      max(r["y"]+r["h"]+1 for _,r in frames)))
            for pic,r in frames:
                page.paste(pic,(r["x"],r["y"]))
            page.save(output / file)


def standalone(record):
    return {"image":record["image"], "x":0, "y":0, "w":record["w"], "h":record["h"]}


def add_historical_newsstand(document, output, historic_ipa=None):
    # 5.5.0 retains the green newsstand's item definition. Its last shipped frame is in 1.0.1.
    relative = "shop/green-newsstand.png"
    target = output / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    if historic_ipa is not None:
        from legacy_textures import atlas_frame, decode_texture
        with ZipFile(historic_ipa) as archive:
            sheet_path = next(p for p in archive.namelist() if p.endswith("/store1iPhone-hd.plist"))
            sheet = plistlib.loads(archive.read(sheet_path))
            texture = sheet_path.rsplit("/", 1)[0] + "/" + sheet["metadata"]["textureFileName"]
            frame = atlas_frame(decode_texture(archive.read(texture)), sheet["frames"]["14134.png"])
        if hashlib.sha256(frame.tobytes()).hexdigest() != "dfd333d08310e4956249858bec22c7b53a88fdde7cd0ec0f53a9dd43b9c8c099":
            raise ValueError("Expected the green newsstand from the 1.0.1 HD atlas.")
        frame.save(target)
    else:
        source = Path(__file__).resolve().parents[2] / "assets" / "manor" / relative
        if source != target.resolve():
            shutil.copyfile(source, target)
    with Image.open(target) as image:
        region = dict(image=relative, x=0, y=0, w=image.width, h=image.height)
    document["items"]["14134"].update(icon=region, world=region, status="known")
    document["sources"]["1.0.1/store1iPhone-hd.plist#14134.png"] = region


def add_catalogue_fallbacks(src, document, output):
    items, sources = document["items"], document["sources"]
    spinach, house = items["3001"], items["5001"]
    items["3032"].update(status="fallback", icon=spinach["icon"], world=spinach["stages"]["mature"],
                         stages={"mature": spinach["stages"]["mature"]}, fallbackItem=3001)
    items["5009"].update(status="fallback", icon=house["icon"], world=house["world"],
                         variants=house["variants"], fallbackItem=5001)

    # These are catalogue previews. The manor still owns the named actors and their animations.
    bindings = [("14165", "93", 0), ("19001", "100", 3), ("23001", "94", 0), ("24001", "95", 4)]
    portraits = AtlasPages()
    for item, actor, offset in bindings:
        image, source, _ = src.action_still(actor, offset)
        icon = portraits.put(image)
        items[item].update(status="actor", icon=icon)
        sources[source] = icon

    portrait_name = "buduoduoiPhone-hd.png"
    portrait = portraits.put(src.sheet(portrait_name))
    items["14166"].update(status="actor", icon=portrait)
    sources[portrait_name] = portrait
    portraits.save(output, "actor-icons")

    # The archive's coupon table references these illustrations as related items.
    for item in ("3116", "3117"):
        items[item]["status"] = "collectible"


def add_offline_decor_art(document, output):
    root = Path(__file__).resolve().parents[2]
    definitions = root / "src/MoleWorld.Simulation/Data/OfflineManorDecorations.json"
    for item_id in json.loads(definitions.read_bytes()):
        relative = f"shop/offline-{item_id}.png"
        source = root / "assets/manor" / relative
        target = output / relative
        if source != target.resolve():
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)
        with Image.open(target) as image:
            region = dict(image=relative, x=0, y=0, w=image.width, h=image.height)
        document["items"][item_id].update(kind="structure", status="offline", icon=region, world=region)


def build_shop(src, props, icons, output, newsstand_ipa=None):
    from crossing_worksites import add_crossing_worksites
    from resident_copters import add_resident_copters
    from import_story.table_reader import APP_ROOT

    # These sheets include dedicated crop shop icons alongside the scene sheets.
    for atlas in EXTRA_ATLASES:
        src.frames[atlas] = plistlib.loads(src.read(atlas + ".plist"))

    native_files = set(src.archive.namelist())
    atlas_pages = AtlasPages()
    provenance = {}
    known_frames = {}
    for key, record in icons.items():
        known_frames[record["source"]] = standalone(record)

    def register(result):
        if result is None:
            return None
        image, source = result
        if source not in known_frames:
            known_frames[source] = atlas_pages.put(image)
        provenance[source] = known_frames[source]
        return known_frames[source]

    def image_file(name):
        if APP_ROOT+name not in native_files:
            return None
        return register((src.sheet(name),name))

    def crop_art(no, phase):
        # The iPad target uses the -hd canvas. Some exceptional files have a leading zero.
        for stem in (str(no),str(no).zfill(5)):
            name = f"{stem}_{phase}iPhone-hd.png"
            if APP_ROOT+name in native_files:
                if no in (3001,3003):
                    family = "spinach" if no==3001 else "potato"
                    p = f"sprites/{family}-{STAGES[phase-2]}.png"
                    w,h=src.sheet(name).size
                    provenance[name]={"image":p,"x":0,"y":0,"w":w,"h":h}
                    return provenance[name]
                return image_file(name)
        for stem in (str(no),str(no).zfill(5)):
            name = f"{stem}_{phase}iPhone.png"
            if APP_ROOT+name in native_files:
                image = src.sheet(name)
                image = image.resize((image.width*2,image.height*2),Image.Resampling.NEAREST)
                return register((image,name+"@2x"))
        return None

    items = {}
    for no, prop in sorted(props.items()):
        typ = int(prop["type"])
        shop = int(prop.get("shop_type",0))
        plant = (typ,shop) in ((3,5),(26,6),(30,7))
        structure = shop in (1,2) and typ in (1,2,4,5,6,7,8,9,10,12,13,14,29)
        kind = "plant" if plant else "structure" if structure else "item"
        named = str(no)
        has_crop_frames = plant or (typ in (3,26,30) and any(
            APP_ROOT+f"{no}_{n}iPhone{res}.png" in native_files for n in range(2,7) for res in ("-hd","")))
        # Shared shop sprites can also supply the icon for an animated world object.
        dedicated = src.find(named+".png") if plant or typ in (3, 26, 30) else None
        shop_item = src.find_id(named) if dedicated is None else None
        icon = register(dedicated or shop_item)
        if no in icons:
            world = standalone(icons[no])
        elif has_crop_frames:
            world = None
        else:
            try:
                world = register(src.object_image(no,prop))
            except KeyError:
                # Some IDs point at sheets referenced by the binary but absent from the IPA.
                world = None
        stages = {}
        if has_crop_frames:
            stages = {name:crop_art(no,index) for index,name in enumerate(STAGES,2)}
            world = stages["mature"]
        if icon is None:
            icon = world
        known = [ref is not None for ref in (icon,world,*stages.values())]
        status = "known" if all(known) else "partial" if any(known) else "unknown"
        variants = {}
        if typ in (4,5,6,7,8,9,12,13,14,15,16,21,22):
            for n in range(1,7):
                key = named+"_"+str(n)
                result = src.find_id(key)
                if result is None and key in src.actions:
                    try:
                        still = src.action_still(key)
                        result = still[:2] if still else None
                    except KeyError:
                        pass
                if result:
                    variants[str(n)]=register(result)
        items[named] = dict(kind=kind,status=status,icon=icon,world=world,stages=stages,variants=variants)

    scaffolds = {n:image_file("building_"+n+"iPad.png") for n in ("2_1","3_1","3_2")}
    seed = image_file("seediPhone-hd.png")
    atlas_pages.save(output)
    document = {"version":1,"items":items,"seed":seed,"construction":scaffolds,"sources":provenance}
    add_crossing_worksites(src, document, output)
    add_resident_copters(src, document, output)
    add_historical_newsstand(document, output, newsstand_ipa)
    add_catalogue_fallbacks(src, document, output)
    add_offline_decor_art(document, output)
    (output/"shop-art.json").write_text(json.dumps(document,ensure_ascii=False,separators=(",",":"))+"\n",encoding="utf-8")
    print("Catalogue art:",dict(Counter(i["status"] for i in items.values())),
          f"{len(atlas_pages.frames)} additional distinct atlas regions")

