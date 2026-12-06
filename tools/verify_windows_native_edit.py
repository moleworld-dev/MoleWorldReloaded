"""Run the published two-file NativeAOT player against a separate copy of the D3D edit fixture."""
import argparse
import ctypes
from ctypes import wintypes
import json
from pathlib import Path
import shutil
import time

from PIL import Image
from verify_windows_native_player import Session, active_window, focus_window, func, pe_header, sha, user


class EditSession(Session):
    def check_focus(self):
        if active_window() != self.hwnd and self.proc.poll() is None:
            get_thread = func(user,"GetWindowThreadProcessId",wintypes.DWORD,wintypes.HWND,ctypes.c_void_p)
            attach = func(user,"AttachThreadInput",wintypes.BOOL,wintypes.DWORD,wintypes.DWORD,wintypes.BOOL)
            current = ctypes.windll.kernel32.GetCurrentThreadId()
            active = get_thread(active_window(),None)
            if active and active != current and attach(current,active,True):
                try:
                    focus_window(self.hwnd)
                finally:
                    attach(current,active,False)
            if active_window() != self.hwnd:
                # Windows unlocks the foreground after a local Alt press. No click is issued
                # until the independently verified target process owns the foreground.
                user.keybd_event(0x12,0,0,0)
                user.keybd_event(0x12,0,2,0)
                focus_window(self.hwnd)
            time.sleep(.12)
        super().check_focus()


def run(publish, fixture, output, reference):
    output.mkdir(parents=True, exist_ok=False)
    (output / "screenshots").mkdir()
    work = output / "player"
    work.mkdir()
    for name in ("MoleWorld.exe","Game.content"):
        shutil.copyfile(publish / name,work / name)
    shutil.copytree(fixture / "userdata",output / "userdata")
    shutil.copyfile(fixture / "edit-receipt.bin",output / "edit-receipt.bin")
    coords = [tuple(map(int,line.split(","))) for line in (fixture / "edit-points.txt").read_text().splitlines()]
    actions = []
    exe = work / "MoleWorld.exe"
    evidence = dict(sha256=sha(exe),pe=pe_header(exe),actions=actions)
    report = output / "native-edit.json"
    s = EditSession.__new__(EditSession)
    try:
        s.__init__(exe,output / "userdata",output / "screenshots",actions,"native-edit")
        s.click(512,686)
        time.sleep(.7)
        s.click(946,711)
        s.click(701,131)
        with Image.open(reference / "edit-map-signs.png") as base:
            s.capture("01-original-edit-signs",base.convert("RGB"),(15,664,147,768),5)
        s.click(*coords[0])
        with Image.open(reference / "edit-reload-tools.png") as base:
            x,y=coords[2]
            s.capture("02-attached-tools",base.convert("RGB"),(x-30,y-28,x+210,y+29),8)
        s.click(*coords[1])
        s.capture("03-flip-preview")
        s.click(*coords[2])
        with Image.open(reference / "edit-map-signs.png") as base:
            s.capture("04-confirmed",base.convert("RGB"),(900,690,993,744),7)
        s.click(950,721)
        s.modules()
        s.capture("05-back-to-manor")
        evidence["passed"] = True
    finally:
        if getattr(s,"hwnd",None):
            s.close()
        elif getattr(s,"proc",None) and s.proc.poll() is None:
            s.proc.terminate()
            s.proc.wait(timeout=10)
        report.write_text(json.dumps(evidence,ensure_ascii=False,indent=2),encoding="utf8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("publish","fixture","output","reference"):
        parser.add_argument(name,type=Path)
    args = parser.parse_args()
    run(*(p.resolve() for p in (args.publish,args.fixture,args.output,args.reference)))
