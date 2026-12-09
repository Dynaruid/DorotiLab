"""Generate the same local thumbnail, 100 rows and editable field for the three Windows builds."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]


def run(args, cwd):
    subprocess.run([str(arg) for arg in args], cwd=cwd, check=True, timeout=1200)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('destination', type=Path)
    parser.add_argument('candidate_feed', type=Path)
    args = parser.parse_args()
    dest = args.destination.resolve()
    dest.mkdir(parents=True, exist_ok=False)
    feed = args.candidate_feed.resolve()
    thumbnail = ROOT / 'samples/DorotiCarouselApp/assets/images/record_box/album-0.jpg'
    hive = dest / 'hive'
    run(['dotnet', 'new', 'install', next(feed.glob('Doroti.Templates.*.nupkg')), '--debug:custom-hive', hive], dest)
    app = dest / 'doroti'
    run(['dotnet', 'new', 'doroti-app', '-n', 'ListBench', '-o', app, '--design', 'material', '--debug:custom-hive', hive], dest)
    config = ET.fromstring('<configuration><packageSources><clear/></packageSources><packageSourceMapping/></configuration>')
    for key, value, pattern in [('candidate', str(feed), 'Doroti.*'), ('nuget', 'https://api.nuget.org/v3/index.json', '*')]:
        ET.SubElement(config.find('packageSources'), 'add', key=key, value=value)
        ET.SubElement(ET.SubElement(config.find('packageSourceMapping'), 'packageSource', key=key), 'package', pattern=pattern)
    ET.ElementTree(config).write(app / 'NuGet.Config', encoding='utf-8', xml_declaration=True)
    entry = app / 'src/App.cs'
    source = entry.read_text(encoding='utf-8-sig')
    if source.count('home: new CounterPage()') != 1:
        raise ValueError('Expected the generated Material counter page')
    entry.write_text(source.replace('home: new CounterPage()', 'home: new ListPage()'), encoding='utf-8')
    shutil.copy2(HERE / 'ListPage.cs', app / 'src')
    shutil.copy2(thumbnail, app / 'windows/thumbnail.jpg')
    project = app / 'windows/ListBench.Windows.csproj'
    xml = ET.parse(project)
    ET.SubElement(ET.SubElement(xml.getroot(), 'ItemGroup'), 'Content', Include='thumbnail.jpg',
                  CopyToOutputDirectory='PreserveNewest', CopyToPublishDirectory='PreserveNewest')
    xml.write(project, encoding='utf-8', xml_declaration=True)

    flutter = dest / 'flutter'
    run([shutil.which('flutter'), 'create', '--platforms=windows', '--project-name=list_bench', flutter], dest)
    shutil.copy2(HERE / 'main.dart', flutter / 'lib/main.dart')
    shutil.copy2(thumbnail, flutter / 'thumbnail.jpg')
    pubspec = flutter / 'pubspec.yaml'
    source = pubspec.read_text(encoding='utf-8')
    pubspec.write_text(source.replace('\nflutter:\n', '\nflutter:\n  assets:\n    - thumbnail.jpg\n'), encoding='utf-8')

    tauri = dest / 'tauri'
    www = tauri / 'www'
    www.mkdir(parents=True)
    shutil.copy2(HERE / 'index.html', www)
    shutil.copy2(thumbnail, www / 'thumbnail.jpg')
    (tauri / 'src').mkdir()
    (tauri / 'icons').mkdir()
    shutil.copy2(ROOT / 'packages/platforms/build/Icons/appicon.ico', tauri / 'icons/icon.ico')
    (tauri / 'Cargo.toml').write_text('''[package]
name = "list-bench"
version = "0.1.0"
edition = "2021"
[build-dependencies]
tauri-build = "2"
[dependencies]
tauri = "=2.13.0"
''', encoding='utf-8')
    (tauri / 'build.rs').write_text('fn main() { tauri_build::build() }\n')
    (tauri / 'src/main.rs').write_text('''#![windows_subsystem = "windows"]
fn main() {
    tauri::Builder::default().run(tauri::generate_context!()).expect("run list benchmark");
}
''')
    (tauri / 'tauri.conf.json').write_text(json.dumps(dict(productName='ListBench', version='0.1.0',
        identifier='dev.doroti.benchlist', build=dict(frontendDist='www'),
        app=dict(windows=[dict(title='ListBench', width=720, height=640)]),
        bundle=dict(active=True, targets=['nsis'], icon=['icons/icon.ico'])), indent=2))


if __name__ == '__main__':
    main()
