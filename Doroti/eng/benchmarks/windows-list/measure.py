"""Compare visible list output on one Windows desktop. Requires mss, numpy and psutil."""
import argparse
import ctypes
from ctypes import wintypes
import hashlib
import json
from pathlib import Path
import statistics
import subprocess
import time

import mss
import numpy as np
import psutil

ui = ctypes.windll.user32
ui.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
ui.GetForegroundWindow.restype = wintypes.HWND
ui.GetAncestor.restype = wintypes.HWND
ui.SetWindowPos.argtypes = [wintypes.HWND, wintypes.HWND, ctypes.c_int, ctypes.c_int,
                            ctypes.c_int, ctypes.c_int, wintypes.UINT]
ui.WindowFromPoint.argtypes = [wintypes.POINT]
ui.WindowFromPoint.restype = wintypes.HWND
enum_callback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)


def window_for(pid):
    matches = []

    @enum_callback
    def visit(hwnd, _):
        owner = wintypes.DWORD()
        ui.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
        if owner.value == pid and ui.IsWindowVisible(hwnd):
            rect = wintypes.RECT()
            ui.GetClientRect(hwnd, ctypes.byref(rect))
            if rect.right > 250 and rect.bottom > 250:
                matches.append(hwnd)
        return True

    ui.EnumWindows(visit, 0)
    return matches[0] if matches else None


def rect(hwnd):
    client = wintypes.RECT()
    ui.GetClientRect(hwnd, ctypes.byref(client))
    origin = wintypes.POINT()
    ui.ClientToScreen(hwnd, ctypes.byref(origin))
    return origin.x, origin.y, client.right, client.bottom


def arrange(hwnd):
    # A runner can restore its saved window size after creating the HWND.
    ui.ShowWindow(hwnd, 9)
    for _ in range(15):
        _, _, w, h = rect(hwnd)
        outer = wintypes.RECT()
        ui.GetWindowRect(hwnd, ctypes.byref(outer))
        if not ui.SetWindowPos(hwnd, -1, 64, 64, outer.right - outer.left - w + 720,
                               outer.bottom - outer.top - h + 1000, 0x0040):
            raise ctypes.WinError()
        ui.SetForegroundWindow(hwnd)
        time.sleep(.04)
        if rect(hwnd)[2:] == (720, 1000):
            break
    return rect(hwnd)


def mouse_target(hwnd, x, y):
    top = ui.GetAncestor(ui.WindowFromPoint(wintypes.POINT(x, y)), 2)
    if top != hwnd:
        name = ctypes.create_unicode_buffer(256)
        ui.GetClassNameW(top, name, len(name))
        raise RuntimeError(f'The measurement region is covered by window class {name.value}')
    ui.SetCursorPos(x, y)


def measure(app, capture):
    begin = time.perf_counter()
    proc = subprocess.Popen([str(app)], cwd=app.parent)
    hwnd = None
    try:
        while time.perf_counter() - begin < 40 and proc.poll() is None:
            hwnd = window_for(proc.pid)
            if hwnd:
                break
            time.sleep(.01)
        if not hwnd:
            raise RuntimeError(f'{app.name} did not open a window (exit={proc.poll()})')
        x, y, w, h = arrange(hwnd)
        if (w, h) != (720, 1000):
            raise RuntimeError(f'{app.name} client dimensions differ: {w} x {h}')
        mouse_target(hwnd, x + 180, y + 180)
        region = dict(left=x + 1, top=y + 100, width=170, height=340)
        while time.perf_counter() - begin < 50:
            pixels = np.asarray(capture.grab(region))[:, :, :3]
            # Wait for colored thumbnail interiors in two different rows. A title
            # bar, blank client or monochrome text field cannot satisfy this check.
            color = np.ptp(pixels.astype(np.int16), axis=2) > 35
            if all(np.count_nonzero(color[start:start + 64, :60]) > 180 for start in [64, 160]):
                break
        else:
            raise RuntimeError('The expected local thumbnails were not visible')
        first = (time.perf_counter() - begin) * 1000
        mouse_target(hwnd, x + 90, y + 24)
        ui.mouse_event(2, 0, 0, 0, 0)
        ui.mouse_event(4, 0, 0, 0, 0)
        if ui.GetForegroundWindow() != hwnd:
            raise RuntimeError('The application did not receive keyboard focus')
        for key in b'ALBUM':
            ui.keybd_event(key, 0, 0, 0)
            ui.keybd_event(key, 0, 2, 0)
        mouse_target(hwnd, x + 180, y + 180)
        start = time.perf_counter()
        changes, samples, last, wheel = [], [], None, 0
        while time.perf_counter() - start < 1.8:
            elapsed = time.perf_counter() - start
            if wheel < 12 and elapsed >= .1 + .09 * wheel:
                mouse_target(hwnd, x + 180, y + 180)
                ui.mouse_event(0x800, 0, 0, -120 if wheel < 6 else 120, 0)
                wheel += 1
            ctypes.windll.dwmapi.DwmFlush()
            frame = hashlib.blake2b(capture.grab(region).raw, digest_size=8).digest()
            now = (time.perf_counter() - start) * 1000
            if last is not None and last != frame:
                changes.append(now)
            samples.append(now)
            last = frame
        if wheel != 12 or len(changes) < 3:
            raise RuntimeError('Not enough visible changes in the scroll viewport')
        intervals = np.diff(changes)
        process = psutil.Process(proc.pid)
        family = [process, *process.children(recursive=True)]
        working_set = sum(p.memory_info().rss for p in family if p.is_running())
        return dict(firstThumbnailMs=first, observedChangeIntervalP95Ms=float(np.percentile(intervals, 95)),
                    samplingIntervalP95Ms=float(np.percentile(np.diff(samples), 95)), visibleChanges=len(changes),
                    rootWorkingSetBytes=process.memory_info().rss, familyWorkingSetBytes=working_set,
                    processes=[p.name() for p in family if p.is_running()])
    finally:
        if hwnd:
            ui.PostMessageW(hwnd, 0x10, 0, 0)
        try:
            proc.wait(timeout=6)
        except subprocess.TimeoutExpired:
            proc.kill()
            proc.wait()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ['doroti', 'flutter', 'tauri', 'output']:
        parser.add_argument('--' + name, type=Path, required=True)
    args = parser.parse_args()
    apps = [(name, getattr(args, name).resolve()) for name in ['doroti', 'flutter', 'tauri']]
    rows = []
    with mss.MSS() as capture:
        for repeat in range(3):
            for name, app in apps[repeat:] + apps[:repeat]:
                result = measure(app, capture)
                rows.append(dict(app=name, repeat=repeat + 1, **result))
                args.output.write_text(json.dumps(rows, indent=2) + '\n')
    for name, _ in apps:
        values = [row['firstThumbnailMs'] for row in rows if row['app'] == name]
        print(name, 'median process start to visible thumbnails (ms)', round(statistics.median(values), 1))


if __name__ == '__main__':
    main()
