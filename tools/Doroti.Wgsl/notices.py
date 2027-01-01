"""Writes THIRD-PARTY-NOTICES.txt for the doroti-wgsl binary from Cargo.lock.

    python tools/Doroti.Wgsl/notices.py          rewrite the file
    python tools/Doroti.Wgsl/notices.py --check  fail if the file is not current

The crates are the ones Cargo.lock pins; their licence files are read from the local
Cargo registry, so run `cargo fetch --locked` in this directory first. A licence text
that several crates carry word for word is printed once.
"""
import hashlib, json, subprocess, sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
OUTPUT = HERE / 'THIRD-PARTY-NOTICES.txt'
PREFIXES = ('LICENSE', 'LICENCE', 'COPYING', 'NOTICE', 'UNLICENSE')


def main():
    metadata = json.loads(subprocess.check_output(
        ['cargo', 'metadata', '--locked', '--offline', '--format-version', '1'], cwd=HERE))
    packages = sorted((p for p in metadata['packages'] if p['name'] != 'doroti-wgsl'),
                      key=lambda p: (p['name'], p['version']))
    lines = ['Third-party notices for doroti-wgsl', '',
             'doroti-wgsl, the WGSL compiler of Doroti, is built from the Rust crates below, at the',
             'versions its Cargo.lock pins. Crates used only while compiling it are listed as well.',
             'Each is offered under the licence expression named beside it; the licence texts the',
             'crates carry follow the list.', '',
             'Crates', '------', '']
    texts = {}
    for package in packages:
        name = f"{package['name']} {package['version']}"
        lines.append(f"{name} | {package.get('license') or 'see its licence files'} | {package.get('repository') or ''}".rstrip(' |'))
        directory = Path(package['manifest_path']).parent
        found = sorted(f for f in directory.iterdir() if f.is_file() and f.name.upper().startswith(PREFIXES))
        if not found:
            texts.setdefault(('', '(no licence file in the crate; its licence is the one named in the list above)'), []).append(name)
        for file in found:
            text = '\n'.join(line.rstrip() for line in file.read_text(encoding='utf-8', errors='replace').replace('\r\n', '\n').split('\n')).strip('\n')
            texts.setdefault((hashlib.sha256(text.encode()).hexdigest(), text), []).append(f'{name} ({file.name})')
    lines += ['', 'Licence texts', '-------------']
    for (_, text), owners in sorted(texts.items(), key=lambda item: item[1]):
        lines += ['', '=' * 78, 'From: ' + ', '.join(owners), '=' * 78, '', text]
    result = '\n'.join(lines) + '\n'
    if '--check' in sys.argv:
        if not OUTPUT.is_file() or OUTPUT.read_text(encoding='utf-8') != result:
            sys.exit('THIRD-PARTY-NOTICES.txt is not current: run python tools/Doroti.Wgsl/notices.py')
        return
    OUTPUT.write_text(result, encoding='utf-8', newline='\n')


if __name__ == '__main__':
    main()
