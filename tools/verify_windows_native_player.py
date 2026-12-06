"""Exercise an isolated, two-file Windows AOT player through its retail Win32 window.

The optional --audio check samples the player's Windows Core Audio session with pycaw.
"""
import argparse
import ctypes as C
from ctypes import wintypes as W
import hashlib
import json
from ipaddress import ip_address
from pathlib import Path
import shutil
import struct
import subprocess
import time
from zipfile import ZipFile

from PIL import Image, ImageChops, ImageGrab, ImageStat


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def demand(condition, message):
    if not condition:
        raise RuntimeError(message)


def func(lib, name, returns, *args):
    f = getattr(lib, name)
    f.restype, f.argtypes = returns, args
    return f


user = C.WinDLL("user32", use_last_error=True)
user.SetProcessDPIAware()
enum_callback = C.WINFUNCTYPE(W.BOOL, W.HWND, W.LPARAM)
enum_windows = func(user, "EnumWindows", W.BOOL, enum_callback, W.LPARAM)
pid_for = func(user, "GetWindowThreadProcessId", W.DWORD, W.HWND, C.POINTER(W.DWORD))
visible = func(user, "IsWindowVisible", W.BOOL, W.HWND)
title_for = func(user, "GetWindowTextW", C.c_int, W.HWND, W.LPWSTR, C.c_int)
get_rect = func(user, "GetClientRect", W.BOOL, W.HWND, C.POINTER(W.RECT))
to_screen = func(user, "ClientToScreen", W.BOOL, W.HWND, C.POINTER(W.POINT))
position_window = func(user, "SetWindowPos", W.BOOL, W.HWND, W.HWND, C.c_int, C.c_int, C.c_int, C.c_int, W.UINT)
focus_window = func(user, "SetForegroundWindow", W.BOOL, W.HWND)
active_window = func(user, "GetForegroundWindow", W.HWND)
cursor = func(user, "SetCursorPos", W.BOOL, C.c_int, C.c_int)
post = func(user, "PostMessageW", W.BOOL, W.HWND, W.UINT, W.WPARAM, W.LPARAM)


class Mouse(C.Structure):
    _fields_ = [("dx", W.LONG), ("dy", W.LONG), ("data", W.DWORD), ("flags", W.DWORD),
                ("time", W.DWORD), ("extra", C.c_size_t)]


class Key(C.Structure):
    _fields_ = [("vk", W.WORD), ("scan", W.WORD), ("flags", W.DWORD), ("time", W.DWORD), ("extra", C.c_size_t)]


class Input(C.Structure):
    class Data(C.Union):
        _fields_ = [("mouse", Mouse), ("key", Key)]
    _fields_ = [("type", W.DWORD), ("data", Data)]


send = func(user, "SendInput", W.UINT, W.UINT, C.POINTER(Input), C.c_int)


def inject(event):
    demand(send(1, C.byref(event), C.sizeof(event)) == 1, f"SendInput failed: {C.get_last_error()}")


def windows(pid):
    matches = []
    @enum_callback
    def collect(handle, _):
        process_id = W.DWORD()
        pid_for(handle, C.byref(process_id))
        if process_id.value == pid and visible(handle):
            name = C.create_unicode_buffer(256)
            title_for(handle, name, 256)
            if "Direct3D11" in name.value:
                matches.append((handle, name.value))
        return True
    enum_windows(collect, 0)
    return matches


def snapshot_home(root):
    path = saved_file(root, "home.bin")
    raw = path.read_bytes()
    demand(len(raw) >= 53 and raw[:4] == b"MOLF", "unexpected manor save header")
    version = raw[4]
    if version in (44, 45):
        wallet_offset = 17
    elif 18 <= version <= 22:
        wallet_offset = 25
    else:
        raise RuntimeError(f"Unsupported manor save version {version}")
    value = 2166136261
    for byte in raw[:-4]:
        value = ((value ^ byte) * 16777619) & 0xffffffff
    demand(value == int.from_bytes(raw[-4:], "little"), "invalid manor save checksum")
    coins, harvested, count = struct.unpack_from("<iii", raw, wallet_offset)
    crops = []
    offset = wallet_offset + 12
    demand(0 <= count <= (len(raw) - offset - 24) // 21, "invalid manor crop count")
    for _ in range(count):
        x, y, stage, planted_at, item = struct.unpack_from("<iiBqi", raw, offset)
        crops.append(dict(x=x, y=y, stage=stage, plantedAt=planted_at, item=item))
        offset += 21
    experience, shells, quest, progress, spinach = struct.unpack_from("<5i", raw, offset)
    return dict(version=version, coins=coins, harvested=harvested, spinach=spinach, crops=crops,
                sha256=sha(path), path=str(path.relative_to(root)), experience=experience, shells=shells,
                quest=quest, progress=progress)


def saved_file(root, name):
    paths = list(root.rglob(name))
    demand(len(paths) == 1, f"Expected one {name} in the isolated player data, found {len(paths)}")
    return paths[0]


def snapshot_profile(root):
    path = saved_file(root, "profile.bin")
    raw = path.read_bytes()
    demand(raw[:4] in (b"MWP1", b"MWP2") and len(raw) >= 13, "invalid portrait save")
    return dict(selected=raw[4], sha256=sha(path), path=str(path.relative_to(root)))


def pe_header(exe):
    raw = exe.read_bytes()
    pe = struct.unpack_from("<I", raw, 60)[0]
    demand(raw[pe:pe + 4] == b"PE\0\0", "invalid PE image")
    machine = struct.unpack_from("<H", raw, pe + 4)[0]
    opt = pe + 24
    demand(machine == 0x8664 and struct.unpack_from("<H", raw, opt)[0] == 0x20b, "not an x64 PE32+")
    clr_rva, clr_size = struct.unpack_from("<II", raw, opt + 112 + 14 * 8)
    demand((clr_rva, clr_size) == (0, 0), "managed CLR header present")
    return dict(machine="AMD64", clrHeaderRva=clr_rva, clrHeaderSize=clr_size)


class Session:
    def __init__(self, player, profile, shots, reports, phase):
        self.phase, self.reports, self.shots = phase, reports, shots
        self.proc = subprocess.Popen([str(player), "--data-root", str(profile)], cwd=player.parent)
        self.hwnd = None
        self.audio_meters = []
        try:
            self.attach_window()
        except Exception:
            if self.proc.poll() is None:
                if self.hwnd:
                    post(self.hwnd, 0x0010, 0, 0)
                try:
                    self.proc.wait(timeout=2)
                except subprocess.TimeoutExpired:
                    self.proc.terminate()
                    self.proc.wait(timeout=10)
            raise

    def attach_window(self):
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            demand(self.proc.poll() is None, f"player exited on launch: {self.proc.returncode}")
            candidates = windows(self.proc.pid)
            if len(candidates) == 1:
                self.hwnd, self.title = candidates[0]
                break
            time.sleep(.1)
        demand(self.hwnd, "no Direct3D11 player window")
        position_window(self.hwnd, -1, 25, 18, 0, 0, 0x0001 | 0x0040)
        focus_window(self.hwnd)
        time.sleep(.8)
        self.check_focus()
        self.log("launch", pid=self.proc.pid, hwnd=self.hwnd, title=self.title, clientCrop=self.bounds())

    def log(self, action, **values):
        self.reports.append(dict(phase=self.phase, action=action, **values))
        print(f"{self.phase} {action} {values}", flush=True)

    def check_focus(self):
        demand(self.proc.poll() is None and active_window() == self.hwnd, "player is not foreground")

    def bounds(self):
        r, p = W.RECT(), W.POINT(0, 0)
        demand(get_rect(self.hwnd, C.byref(r)) and to_screen(self.hwnd, C.byref(p)), "cannot locate client area")
        scale = min(r.right / 1024, r.bottom / 768)
        x, y = p.x + round((r.right - 1024 * scale) / 2), p.y + round((r.bottom - 768 * scale) / 2)
        return (x, y, x + round(1024 * scale), y + round(768 * scale))

    def click(self, x, y, settle=.19):
        self.check_focus()
        left, top, right, bottom = self.bounds()
        demand(cursor(left + round(x / 1024 * (right - left)), top + round(y / 768 * (bottom - top))), "cannot move pointer")
        for flag in (0x0002, 0x0004):
            event = Input()
            event.data.mouse.flags = flag
            inject(event)
            if flag == 0x0002:
                time.sleep(.06)
        self.log("click", x=x, y=y)
        time.sleep(settle)

    def key(self, virtual_key):
        self.check_focus()
        for flag in (0, 2):
            event = Input()
            event.type = 1
            event.data.key.vk, event.data.key.flags = virtual_key, flag
            inject(event)
            time.sleep(.06)
        self.log("key", vk=virtual_key)
        time.sleep(.2)

    def escape(self):
        self.key(0x1b)

    def capture(self, name, ref=None, box=None, threshold=None):
        self.check_focus()
        deadline = time.monotonic() + 5
        sample = None
        while time.monotonic() < deadline:
            image = ImageGrab.grab(bbox=self.bounds(), all_screens=True).convert("RGB").resize((1024, 768))
            if ref:
                def small(im):
                    return im.crop(box).resize((96, 72))
                sample = sum(ImageStat.Stat(ImageChops.difference(small(image), small(ref))).mean) / 3
                if sample > threshold:
                    time.sleep(.15)
                    continue
            break
        path = self.shots / (name + ".png")
        image.save(path)
        self.log("screenshot", file=path.name, sha256=sha(path), meanRgbDifference=sample, threshold=threshold)
        if sample is not None: demand(sample <= threshold, f"{name} differs from the reference (mean {sample:.2f})")
        return image

    def verify_art(self, name, asset, at, maximum_error=8, crop=None):
        with Image.open(asset) as original:
            source = original.convert("RGBA")
        if crop:
            source = source.crop(crop)
        mask = source.getchannel("A").point(lambda a: 255 if a >= 250 else 0)
        demand(mask.histogram()[255] > 50, f"No opaque comparison pixels in {asset.name}")
        x, y = at
        bounds = x, y, x + source.width, y + source.height
        limit = time.monotonic() + 3
        error = float("inf")
        while time.monotonic() < limit:
            self.check_focus()
            actual = ImageGrab.grab(bbox=self.bounds(), all_screens=True).convert("RGB").resize((1024, 768))
            error = sum(ImageStat.Stat(ImageChops.difference(actual.crop(bounds), source.convert("RGB")), mask).mean) / 3
            if error <= maximum_error:
                break
            time.sleep(.1)
        path = self.shots / (name + ".png")
        actual.save(path)
        self.log("art", file=path.name, sha256=sha(path), source=asset.name, position=at,
                 meanRgbDifference=round(error, 3), threshold=maximum_error)
        demand(error <= maximum_error, f"{name} differs from {asset.name} (mean {error:.2f})")

    def audio_peak(self, action, seconds=1):
        from pycaw.pycaw import AudioUtilities, IAudioMeterInformation

        self.check_focus()
        deadline = time.monotonic() + seconds
        while not self.audio_meters and time.monotonic() < deadline:
            self.audio_meters = [session._ctl.QueryInterface(IAudioMeterInformation)
                                 for session in AudioUtilities.GetAllSessions() if session.ProcessId == self.proc.pid]
            if not self.audio_meters:
                time.sleep(.025)
        demand(self.audio_meters, "No Core Audio session belonged to the player process")
        peak = 0.0
        while time.monotonic() < deadline:
            peak = max(peak, *(meter.GetPeakValue() for meter in self.audio_meters))
            time.sleep(.008)
        self.log("audio-peak", label=action, pid=self.proc.pid, sessions=len(self.audio_meters), peak=round(peak, 6))
        return peak

    def network_snapshot(self):
        import psutil

        connections = psutil.Process(self.proc.pid).net_connections(kind="inet")
        remote = sorted({f"{row.raddr.ip}:{row.raddr.port}" for row in connections
                         if row.raddr and not ip_address(row.raddr.ip).is_loopback})
        self.log("network-snapshot", pid=self.proc.pid, remote=remote)
        demand(not remote, "The isolated player opened an external connection")


    def modules(self):
        expr = (f"@(Get-Process -Id {self.proc.pid} -ErrorAction Stop).Modules | "
                "ForEach-Object { $_.FileName } | ConvertTo-Json -Compress")
        result = subprocess.check_output(["powershell", "-NoProfile", "-NonInteractive", "-Command", expr], encoding="utf8")
        mods = sorted(json.loads(result), key=str.lower)
        names = {Path(m).name.lower() for m in mods}
        demand("moleworld.exe" in names and "d3d11.dll" in names, "player/D3D11 absent from module list")
        demand(not names.intersection({"coreclr.dll", "clrjit.dll", "hostfxr.dll", "hostpolicy.dll", "clr.dll"}), "a CLR runtime module was loaded")
        path = self.shots.parent / f"modules-{self.phase}.json"
        path.write_text(json.dumps(mods, ensure_ascii=False, indent=2) + "\n", encoding="utf8")
        self.log("modules", sampled=len(mods), list=path.name, d3d11=True, coreclr=False, clrjit=False)

    def close(self):
        if self.proc.poll() is not None: return
        post(self.hwnd, 0x0010, 0, 0)
        try:
            code = self.proc.wait(timeout=10)
        except subprocess.TimeoutExpired:
            self.proc.terminate()
            self.proc.wait(timeout=10)
            raise RuntimeError("Player did not close its window after WM_CLOSE") from None
        self.log("window-close", exitCode=code)
        demand(code == 0, f"player exit code {code}")


def run(publish, output, check_audio=False, check_network=False):
    output.mkdir(parents=True, exist_ok=False)
    for dest in ("player", "screenshots", "userdata"): (output / dest).mkdir()
    player = output / "player" / "MoleWorld.exe"
    expected_files = ("MoleWorld.exe", "Game.content")
    if publish.is_file():
        with ZipFile(publish) as archive:
            demand(sorted(archive.namelist()) == sorted(expected_files), "package is not an isolated two-file player")
            for filename in expected_files:
                with archive.open(filename) as src, (player.parent / filename).open("wb") as dst:
                    shutil.copyfileobj(src, dst)
    else:
        for filename in expected_files:
            shutil.copy2(publish / filename, player.parent / filename)
    evidence = dict(input=str(publish), executable=sha(player),
                    gameContent=sha(player.with_name("Game.content")), pe=pe_header(player), actions=[], saves={})
    if publish.is_file():
        evidence["archiveSha256"] = sha(publish)
    userdata, shots = output / "userdata", output / "screenshots"
    assets = Path(__file__).resolve().parents[1] / "assets"
    # Original starting bed at tile (86,15) and the 4:3 retail map's reset camera (2518,0).
    bed = (92, 480)

    def art(s, name, source, x, y, maximum_error=8, crop=None):
        s.verify_art(name, assets / (source + ".png"), (x, y), maximum_error, crop)

    def manor(s, name):
        # The first-task arrow animates across the left edge of the build sign.
        art(s, name, "ui/HudBuild", 922, 664, maximum_error=10, crop=(42, 0, 129, 104))

    def home(label):
        data = snapshot_home(userdata)
        evidence["saves"][label] = data
        return data

    def profile(label):
        data = snapshot_profile(userdata)
        evidence["saves"][label] = data
        return data

    def write():
        (output / "receipt.json").write_text(json.dumps(evidence, ensure_ascii=False, indent=2) + "\n", encoding="utf8")

    def settings(s, prefix):
        s.click(978, 729)
        s.click(908, 592)
        art(s, prefix + "-settings", "ui/TitleSettingsHeading", 447, 28)

    def options(label):
        path = saved_file(userdata, "options.bin")
        payload = path.read_bytes()
        demand(payload == bytes((2, 1, 15)), f"Unexpected local options {list(payload)}")
        evidence["saves"][label] = dict(bytes=list(payload), sha256=sha(path), path=str(path.relative_to(userdata)))

    def story(label, chapter, line):
        path = saved_file(userdata, "home-story.bin")
        demand(path.read_bytes() == struct.pack("<4sii", b"MWS2", chapter, line), f"Unexpected story position at {label}")
        evidence["saves"][label] = dict(chapter=chapter, line=line, sha256=sha(path))

    def archived_illustrations(s):
        catalogue = json.loads((assets / "manor/shop-art.json").read_text(encoding="utf8"))["items"]
        s.click(370, 40)
        for item, x, y, name in (("3116", 432, 683, "15-archived-kite"), ("3117", 591, 683, "16-archived-mugwort")):
            region = catalogue[item]["icon"]
            u, v, w, h = (region[key] for key in ("x", "y", "w", "h"))
            s.verify_art(name, assets / "manor" / region["image"], (x - w // 2, y - h // 2),
                         maximum_error=12, crop=(u, v, u + w, v + h))
        s.click(432, 695)
        s.capture("17-archived-kite-tooltip")

    try:
        s = Session(player, userdata, shots, evidence["actions"], "first")
        try:
            art(s, "01-title", "ui/TitleCorner", 941, 686)
            settings(s, "02")
            s.click(218, 495)  # Keep sound effects enabled and mute the music.
            s.click(770, 502)  # Keep daytime art stable for comparison to the asset files.
            options("configured")
            art(s, "03-music-off", "ui/TitleMusicOff", 283, 424)
            s.click(978, 43)
            s.click(512, 686)
            s.capture("04-prologue")
            story("prologue", 1, 0)
            s.escape()
            art(s, "04a-first-task", "ui/quests/QuestConfirm", 832, 677)
            story("finished-prologue", 2, -1)
            s.click(891, 703)  # Accept the first task before interacting with the crop.
            manor(s, "05-manor")
            initial = home("initial")
            demand(initial["coins"] == 300 and initial["harvested"] == 0 and initial["quest"] == 1 and
                   any(c["item"] == 3001 for c in initial["crops"]), "Fresh estate expected")
            s.click(66, 60); s.click(180, 260)
            art(s, "06-avatar-equipped", "ui/native/IpadButtonClose", 945, 10)
            demand(profile("equipped")["selected"] == 1, "portrait 1 was not equipped")
            s.escape()
            s.key(ord("B"))
            art(s, "07-shop", "ui/native/IpadStoreBack", 352, 0, crop=(352, 0, 420, 118))
            s.escape()
            if check_audio:
                time.sleep(.8)
                idle_peak = s.audio_peak("idle with music disabled")
                demand(idle_peak < .0001, "Unexpected sound before the harvest")
            s.click(*bed, settle=0 if check_audio else .19)
            if check_audio:
                demand(s.audio_peak("spinach harvest effect") > max(.0001, idle_peak * 4), "No audio from the player's harvest effect")
            after = home("harvest")
            demand(after["coins"] == 301 and after["harvested"] == 1 and after["spinach"] == 1, "harvest was not credited exactly once")
            s.capture("08-first-harvest")
            if check_network:
                s.network_snapshot()
            s.modules()
            s.click(*bed)
            art(s, "09-seed-picker", "ui/field/FieldClose", 945, 10)
            s.click(802, 194)
            planted = home("planted")
            demand(planted["harvested"] == 1 and planted["coins"] == 301 and len(planted["crops"]) == 1 and
                   planted["crops"][0]["item"] == 3001 and planted["crops"][0]["plantedAt"] > initial["crops"][0]["plantedAt"], "new spinach not persisted")
            s.capture("10-plant-dispatched")
        finally:
            s.close()
            write()
        first_pid = s.proc.pid
        suspended = home("suspended")
        demand(suspended["harvested"] == 1 and len(suspended["crops"]) == 1 and suspended["crops"][0]["item"] == 3001,
               "the closed player did not preserve the dispatched spinach")
        # On closing, the client settles an en-route worker at the bed. Leave the whole growth period offline.
        grown_at = suspended["crops"][0]["plantedAt"] / 1000 + 10.5
        offline_wait = max(0, grown_at - time.time())
        demand(0 < offline_wait <= 11, f"Unexpected offline spinach growth duration {offline_wait:.3f}s")
        time.sleep(offline_wait)
        evidence["offlineGrowthSeconds"] = round(offline_wait, 3)
        s = Session(player, userdata, shots, evidence["actions"], "restart")
        try:
            demand(s.proc.pid != first_pid, "restart must create a new OS process")
            art(s, "11-restart-title", "ui/TitleCorner", 941, 686)
            options("restored-options")
            settings(s, "11a")
            art(s, "11b-restored-music-off", "ui/TitleMusicOff", 283, 424)
            s.click(978, 43)
            s.click(512, 686)
            manor(s, "12-restored-manor")
            story("restored-story", 2, -1)
            restored = home("restored")
            for key in ("coins", "harvested", "spinach", "quest"):
                demand(restored[key] == planted[key], f"restart changed {key}")
            bed_state = restored["crops"]
            demand(len(bed_state) == 1 and all(bed_state[0][key] == planted["crops"][0][key] for key in ("x", "y", "item")),
                   "restart did not restore the spinach plot")
            s.capture("13-mature-after-offline-growth")
            s.click(92, 391)  # The mature spinach flag remains clickable throughout its bobbing cycle.
            deadline = time.monotonic() + 3
            while snapshot_home(userdata)["harvested"] < 2 and time.monotonic() < deadline:
                time.sleep(.1)
            second = home("harvest-after-restart")
            demand(second["harvested"] == 2 and second["spinach"] == 2 and second["coins"] == 302 and not second["crops"],
                   "restored crop could not be harvested exactly once")
            s.capture("14-restored-harvest")
            s.click(66, 60)
            art(s, "14a-restored-avatar", "ui/native/IpadButtonClose", 945, 10)
            demand(profile("restored-avatar")["selected"] == 1, "restart lost the equipped portrait")
            s.escape()
            if check_network:
                s.network_snapshot()
            s.modules()
            archived_illustrations(s)
        finally:
            s.close()
        evidence["passed"] = True
    except Exception as error:
        evidence.update(passed=False, error=str(error))
        raise
    finally:
        write()
    print(f"Passed: {output / 'receipt.json'}", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("publish", type=Path, help="publish directory or a two-file player ZIP")
    parser.add_argument("output", type=Path, help="a NEW directory; retains test profile, screenshots, and both module lists")
    parser.add_argument("--audio", action="store_true", help="require real per-process Windows audio output (needs pycaw)")
    parser.add_argument("--network", action="store_true", help="check for external connections at both progress checkpoints (needs psutil)")
    args = parser.parse_args()
    run(args.publish.resolve(), args.output.resolve(), args.audio, args.network)
