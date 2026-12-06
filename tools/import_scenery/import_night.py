"""Import the iPad manor window lights, night-only artwork and emitters from MoleWorld 5.5.0."""
import argparse
from collections import defaultdict
import plistlib
from pathlib import Path
from zipfile import ZipFile

from PIL import Image
from import_scenery import ROOT, Sources, compact_sheet, write_json
from import_manor import atlas_frame, read_table

# NightLayer.addNightLightEffect 0x2063C4. All unnamed lamps use roomlight.
PRIMARY = {
    14046:"roadlight1",14047:"roadlight1",14511:"roadlight1",18110:"roadlight1",18111:"roadlight1",
    22013:"roadlight1",16002:"roadlight1",22014:"snow_roadlamp_light",16222:"horseLight",16223:"MonsterLight",
    14160:"roadlight2",14514:"starlight",14516:"starlight",14525:"dragonLight",14282:"phoenixLight",
    22028:"lanternLight",22029:"lanternLight",14911:"trainlight",16126:"mashroomlight",
    **{n:f"{n}_light" for n in (16042,16050,16051,16209,16352,16353,16356,16357,16363,16367,16385)},
    **{n:f"{n}_1" for n in (*range(16245,16252),16280,16296,16297,16312)},
}
MIRROR = {22014,16222,16223,14525,14282,14911,16126,16042,16050,16051,
          *range(16245,16252),16280,16296,16297,16312,16352,16353,16356,16357,16363,16367}
PARTICLES = ('firefly','moonlight','moonlightFountain','moonlightPool','treviStar',
             'world_tree_top','world_tree_left','world_tree_right','wish_tree')

def export(ipa, folder):
    with ZipFile(ipa) as z:
        src=Sources(z)
        props={int(r['ID']):r for r in read_table(z,'property.dat')}
        points=plistlib.loads(src.read('LightPosiPad.plist'))
        conf=plistlib.loads(src.read('BanchNodeResource.plist'))
        source=src.sheet(conf['metadata']['textureFileName'])
        images={Path(k).stem:atlas_frame(source,v) for k,v in conf['frames'].items()}
        for no in (14282,14525,22014):
            images[str(no)]=src.find_id(props[no]['day_night_tag'])[0]
        # Packing full source rectangles retains the cocos centre after undoing TexturePacker trims.
        out=Image.new('RGBA',(1024,2048))
        x=y=height=0
        rects={}
        for name,pic in sorted(images.items(),key=lambda p:(-p[1].height,p[0])):
            if x+pic.width+2>out.width:
                y+=height;x=height=0
            assert y+pic.height+2<=out.height
            rects[name]=[x+1,y+1,*pic.size]
            out.paste(pic,(x+1,y+1)); x+=pic.width+2;height=max(height,pic.height+2)
        out.crop((0,0,out.width,y+height)).save(folder/'night_lamps.png')

        # Primary positions are relative to the object. Multiple lights at 0x204790
        # are children of that primary light, in its original image coordinate system.
        bindings=defaultdict(list)
        for key,pos in sorted(points.items()):
            no,grade,*child=map(int,key.split('_'))
            if no not in props: continue
            group=f'{no}_{grade}'
            primary=PRIMARY.get(no,'roomlight')
            name=primary
            coords=[int(pos[d][c]) for d in ('flipx_no','flipx_yes') for c in ('x','y')]
            scale=1
            if child:
                name=primary if no in (14046,14047,14511,18110,18111,22013,16002,14160,14514,14516,22028,22029) else 'roomlight'
                small=no in (16222,16223,14525)
                scale=.25 if small else 1
                parent=points.get(group)
                for i,d in enumerate(('flipx_no','flipx_yes')):
                    for j,c in enumerate(('x','y')):
                        child_anchor=0 if small else images[name].size[j]/2
                        coords[2*i+j]+=int(parent[d][c]) if parent else 0
                        coords[2*i+j]+=child_anchor-images[primary].size[j]/2
            if no==22029: scale*=1.2
            bindings[group].append(dict(frame=name,xy=coords,scale=scale,mirror=not child and no in MIRROR,
                inverse=not child and no==16385))
        write_json(folder/'night_positions.json',dict(frames=rects,bindings=bindings))
        for key,out_name in [('14512_1','night_owl'),('light','night_flame')]:
            sheet,action=src.actions[key]
            compact_sheet(src,sheet,[(key,action,None)],folder,resource=out_name)
        dest=folder/'night_particles';dest.mkdir(exist_ok=True)
        for emitter in PARTICLES:
            spec=plistlib.loads(src.read(emitter+'.plist'))
            texture=Path(spec['textureFileName']).stem
            src.sheet(spec['textureFileName']).save(dest/('night_tex_'+texture+'.png'))
            spec.pop('textureImageData',None)
            if emitter=='firefly':
                # TMFireFlyLayer.addFromPlistFile 0x20AEF4 replaces the editor value.
                spec.update(blendFuncSource=770,blendFuncDestination=1)
            (dest/('night_ps_'+emitter+'.plist')).write_bytes(plistlib.dumps(spec))
    print(f'{len(bindings)} iPad lamp/grade groups; {sum(map(len,bindings.values()))} positions; {len(rects)} frames')

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('ipa',type=Path)
    p.add_argument('--output',type=Path,default=ROOT/'assets/scenery')
    args=p.parse_args()
    export(args.ipa,args.output)
