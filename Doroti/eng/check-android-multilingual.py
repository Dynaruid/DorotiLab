"""Check Testbed's UTF-16 geometry through the Android accessibility tree.

Run with eng/run-with-timeout.py. Install a matching Testbed APK first.
"""
import argparse
import json
from pathlib import Path
import re
import subprocess
import time
import uuid
import xml.etree.ElementTree as ET


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--serial', required=True)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    device = ['adb', '-s', args.serial, 'shell']
    remote = '/data/local/tmp/doroti-text-' + uuid.uuid4().hex + '.xml'

    def shell(*command):
        return subprocess.check_output([*device, *command], encoding='utf-8', timeout=30).strip()

    def nodes():
        shell('uiautomator', 'dump', remote)
        return list(ET.fromstring(shell('cat', remote)).iter('node'))

    def find(predicate):
        deadline = time.monotonic() + 25
        while time.monotonic() < deadline:
            try:
                match = next((node for node in nodes() if predicate(node)), None)
                if match is not None:
                    return match
            except (ET.ParseError, subprocess.CalledProcessError):
                pass
            time.sleep(0.4)
        raise RuntimeError('Expected accessibility node did not appear in Testbed.')

    component = shell('cmd', 'package', 'resolve-activity', '--brief', 'dev.doroti.testbed').splitlines()[-1]
    shell('am', 'start', '-S', '-n', component, '--es', 'doroti_sample', 'input')
    try:
        editor = find(lambda node: node.get('content-desc') == 'Framework input after native views')
        value = editor.get('text')
        results = []
        for phrase in ['한글', 'مرحبا 123', '👩‍💻']:
            button = find(lambda node: node.get('text') == 'Select ' + phrase)
            left, top, right, bottom = map(int, re.findall(r'\d+', button.get('bounds')))
            shell('input', 'tap', str((left + right) // 2), str((top + bottom) // 2))
            start = len(value[:value.index(phrase)].encode('utf-16-le')) // 2
            end = start + len(phrase.encode('utf-16-le')) // 2
            extent = f'{start}→{end}'
            line = find(lambda node: node.get('text', '').startswith('UTF-16 ' + extent + ',')).get('text')
            if (f'semantics {extent},' not in line or 'paint [' not in line or 'caret [' not in line
                    or not re.search(r'runs \d+–\d+', line)):
                raise RuntimeError('Selection and rendered accessibility geometry disagree: ' + line)
            results.append(dict(text=phrase, start=start, end=end, receipt=line))
        args.output.write_text(json.dumps(dict(serial=args.serial, model=shell('getprop', 'ro.product.model'),
            sdk=shell('getprop', 'ro.build.version.sdk'), text=value, selections=results),
            ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    finally:
        shell('rm', '-f', remote)


if __name__ == '__main__':
    main()
