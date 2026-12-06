"""Import the island-only bulk-storage control and the original edit messages."""
import plistlib
import sys
from pathlib import Path
from zipfile import ZipFile

from wind_strings import write_strings
from legacy_textures import atlas_frame, decode_texture
from import_story.table_reader import read_table

def export(ipa):
    out = Path(__file__).resolve().parents[1] / "assets/regions/island-edit"
    out.mkdir(exist_ok=True, parents=True)
    app = "Payload/MoleWorld.app/"
    with ZipFile(ipa) as z:
        sheet = plistlib.loads(z.read(app + "buttonsiPad.plist"))
        atlas = decode_texture(z.read(app + sheet["metadata"]["textureFileName"]))
        atlas_frame(atlas, sheet["frames"]["edit_one_key_store.png"]).save(out / "IslandStoreAll.png")
        strings = plistlib.loads(z.read(app + "zh-Hans.lproj/Localizable.strings"))
        keys = ("ONE_KEY_MOVE_GOODS_WARNING","MOVE_GOODS_WARNING","NO_STORAGE","REMOVE_BUILDING_CONTENT","REMOVE_BUILDING_TITLE","JUNK_SHOP_TOTALPRICE")
        data = {k: strings[k] for k in keys}
        warehouse = next(r for r in read_table(z,"zh-Hans.lproj/property_descriptionHV.dat") if r["ID"]=="32021")
        data["warehouse_note"] = warehouse["description"]
        write_strings(out/"IslandEditText.txt", data)

if __name__ == "__main__":
    export(sys.argv[1])
