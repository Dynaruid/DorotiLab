"""Measure Record Box home entry and 600 ms after a detail fling using SurfaceFlinger."""
import argparse
import json
import math
from pathlib import Path
import re
import shlex
import subprocess
import time
import uuid
import xml.etree.ElementTree as ET


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--serial', required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()

    def shell(command):
        return subprocess.check_output(['adb', '-s', args.serial, 'shell', command], encoding='utf-8', timeout=30).strip()

    hierarchy = '/data/local/tmp/doroti-gallery-' + uuid.uuid4().hex + '.xml'

    def button(label):
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            raw = shell(f'uiautomator dump {hierarchy} >/dev/null && cat {hierarchy}; rm -f {hierarchy}')
            if '</hierarchy>' in raw:
                xml = raw[:raw.index('</hierarchy>') + len('</hierarchy>')]
                for n in ET.fromstring(xml).iter('node'):
                    if n.get('content-desc') == label or n.get('text') == label:
                        l, t, r, b = map(int, re.findall(r'\d+', n.get('bounds')))
                        return (l + r) // 2, (t + b) // 2
            time.sleep(.5)
        raise RuntimeError('Gallery button missing: ' + label)

    def sample(layer, gesture, after_release):
        # Sample the device monotonic clock on the same side of the adb boundary as the gesture.
        clock = 'cat /proc/uptime'
        operation = f'{gesture}; {clock}' if after_release else f'{clock}; {gesture}'
        output = shell(f'dumpsys SurfaceFlinger --latency-clear {layer}; {operation}; sleep 0.65; dumpsys SurfaceFlinger --latency {layer}')
        lines = [line.split() for line in output.splitlines()]
        start = next(float(row[0]) * 1e9 for row in lines if len(row) == 2 and '.' in row[0])
        presents = sorted(set(int(row[1]) for row in lines if len(row) == 3 and row[1].isdigit()
                              and start <= int(row[1]) <= start + 600_000_000))
        intervals = [(b - a) / 1e6 for a, b in zip(presents, presents[1:])]
        # A static home can present just once. Preserve sparse windows instead
        # of selecting only runs that produced enough animation frames.
        return dict(windowStartUptimeNs=int(start), presentationTimesNs=presents,
                    intervalCount=len(intervals),
                    p95Ms=sorted(intervals)[math.ceil(len(intervals) * .95) - 1] if intervals else None,
                    maxMs=max(intervals, default=None), intervalsMs=intervals)

    package = 'dev.doroti.carousel'
    activity = shell('cmd package resolve-activity --brief ' + package).splitlines()[-1]
    shell('am start -S -W -n ' + shlex.quote(activity))
    x, y = button('Show Record Box')
    layers = [line for line in shell('dumpsys SurfaceFlinger --list').splitlines()
              if line.startswith('SurfaceView[' + package + '/') and '(BLAST)' in line]
    if len(layers) != 1:
        raise RuntimeError('Expected one live Carousel SurfaceView BLAST layer')
    layer = shlex.quote(layers[0])
    home = sample(layer, f'input tap {x} {y}', False)
    button('Record Box')
    x, y = button('Open')
    shell(f'input tap {x} {y}')
    time.sleep(1.5)
    width, height = map(int, re.findall(r'(\d+)x(\d+)', shell('wm size'))[-1])
    x, y = width // 2, int(height * .73)
    detail = sample(layer, f'input swipe {x} {y} {x} {int(height * .31)} 220', True)
    args.output.write_text(json.dumps(dict(serial=args.serial, device=shell('getprop ro.product.model'), layer=layers[0],
        homeFirstEntry=home, detailAfterFling=detail), indent=2) + '\n')


if __name__ == '__main__':
    main()
