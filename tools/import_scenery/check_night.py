"""Check restored iPad lamp coordinates and owl/phoenix pixels captured by --session night-scene."""
import argparse
import json
import plistlib
from pathlib import Path
from zipfile import ZipFile

from PIL import Image
from import_scenery import ROOT,Sources
from import_manor import atlas_frame

def shade(pic, rgb):
    out=pic.convert('RGBA')
    bands=out.split()
    return Image.merge('RGBA',tuple(b.point(lambda v:min(255,round(v*2*c/255))) for b,c in zip(bands,rgb))+bands[3:])

def fraction(screen, pic, left, top):
    valid=matched=0
    sample=screen.crop((left,top,left+pic.width,top+pic.height))
    for p,s in zip(pic.get_flattened_data(),sample.get_flattened_data()):
        if p[3]<250:continue
        valid+=1
        if max(abs(p[i]-s[i]) for i in range(3))<=4:matched+=1
    return matched/max(1,valid)

def verify(ipa,images):
    scene=ROOT/'assets/scenery'
    generated=json.loads((scene/'night_positions.json').read_bytes())
    atlas=Image.open(scene/'night_lamps.png').convert('RGBA')
    with ZipFile(ipa) as archive:
        src=Sources(archive)
        conf=plistlib.loads(src.read('BanchNodeResource.plist'))
        lights=src.sheet(conf['metadata']['textureFileName'])
        pos=plistlib.loads(src.read('LightPosiPad.plist'))
        def cut(key):
            x,y,w,h=generated['frames'][key]
            return atlas.crop((x,y,x+w,y+h))
        for key,data in conf['frames'].items():
            assert cut(Path(key).stem).tobytes()==atlas_frame(lights,data).tobytes(),key
        for key in (14282,14525,22014):
            actual,_=src.find_id(str({14282:14283,14525:14527,22014:22021}[key]))
            assert cut(str(key)).tobytes()==actual.tobytes()
        for house in ('5001_2','6003_0','6003_1','6003_2','6004_0','31178_0'):
            loc=pos[house]
            expected=[int(loc[d][axis]) for d in ('flipx_no','flipx_yes') for axis in ('x','y')]
            assert generated['bindings'][house][0]['xy']==expected
        anchors={k:(round(float(x)),round(float(y))) for k,x,y in
            (line.split() for line in (images/'anchors.txt').read_text().splitlines())}
        def screen(name):
            return Image.open(images/(name+'.png')).convert('RGBA')
        deep=screen('night-2130')
        owl_x,owl_y=anchors['owl-foot']
        # first visible day frame established the catalog texture and ASprite's registration point
        day_body,_,day_origin=src.action_still('14512')
        ox=owl_x-round(day_body.width/2)-day_origin[0]
        oy=owl_y-day_body.height-day_origin[1]
        def candidates(action_key, shot, color):
            name,action=src.actions[action_key]
            modules,frames,actions=src.animation(name)
            sheet=src.sheet(name+'iPad.png')
            values=[]
            for fid,t,kx,ky,flags in actions[action]:
                if not t:continue
                tile=Image.new('RGBA',(100,145))
                for mi,dx,dy,pflags in frames[fid]:
                    x,y,w,h=modules[mi]
                    part=sheet.crop((x,y,x+w,y+h))
                    assert flags==0 and pflags in (0,1)
                    if pflags:part=part.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
                    tile.alpha_composite(part,(48+kx+dx,130+ky+dy))
                if color: tile=shade(tile,color)
                values.append((fraction(shot,tile,ox-48,oy-130),fid))
            return max(values)
        owl1=candidates('14512_1',deep,(21,36,64))
        owl2=candidates('14512_1',screen('night-owl-motion'),(21,36,64))
        owl_day=candidates('14512',screen('day-185959'),None)
        dawn=candidates('14512',screen('day-070000'),None)
        day_sheet,day_action=src.actions['14512']
        first=src.animation(day_sheet)[2][day_action][0][0]
        assert dawn[0]>.9 and dawn[1]==first,(dawn,first)
        assert min(owl1[0],owl2[0],owl_day[0])>.9 and owl1[1]!=owl2[1],(owl1,owl2,owl_day)

        x,y=anchors['phoenix-foot']
        lamp=atlas_frame(lights,conf['frames']['phoenixLight.png'])
        sprite=shade(src.find_id('14283')[0],(21,36,64))
        px,py=int(pos['14282_0']['flipx_no']['x']),int(pos['14282_0']['flipx_no']['y'])
        sprite.alpha_composite(lamp,(round(px-lamp.width/2),round(sprite.height-py-lamp.height/2)))
        # A node with 2 x 3 footprint has anchor 2/(2+3).
        score=fraction(deep,sprite,x-round(sprite.width*.4),y-sprite.height)
        assert score>.88,score
        print(f'Original IPA. 45 lamp frames and 3 alternate bodies exact. '
              f'Day owl original frame {owl_day[1]} ({owl_day[0]:.1%}), night {owl1[1]}/{owl2[1]} '
              f'({owl1[0]:.1%}/{owl2[0]:.1%}), dawn restarts day frame {dawn[1]} ({dawn[0]:.1%}), '
              f'night phoenix including original glow {score:.1%}.')

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('ipa',type=Path);p.add_argument('images',type=Path)
    args=p.parse_args();verify(args.ipa,args.images)
