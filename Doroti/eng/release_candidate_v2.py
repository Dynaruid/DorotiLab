"""Independent core/design/provider packing and isolated workspace v2 consumers.

This module owns local unsigned candidates. No remote publication is performed.
"""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import platform as host_platform
import re
import shutil
import subprocess
import sys
import tempfile
import uuid
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[2]
TEMPLATE = ROOT / 'Doroti/templates/Doroti.Templates/content/doroti-app'


def package_metadata(package):
    with zipfile.ZipFile(package) as archive:
        spec = ET.fromstring(archive.read(next(name for name in archive.namelist() if name.endswith('.nuspec'))))
        metadata = next(node for node in spec if node.tag.endswith('metadata'))
        def value(field):
            return next(node.text for node in metadata if node.tag.endswith('}' + field) or node.tag == field)
        return dict(id=value('id'), version=value('version'), sha256=hashlib.sha256(package.read_bytes()).hexdigest(),
                    dependencies={node.attrib['id']: node.attrib['version'] for node in metadata.iter() if node.tag.endswith('dependency')},
                    manifests={name: json.loads(archive.read(name)) for name in archive.namelist()
                               if name.endswith(('doroti-provider.json', 'doroti-target-manifest.json'))},
                    nativeAssets={name: hashlib.sha256(archive.read(name)).hexdigest() for name in archive.namelist()
                                  if name.startswith('runtimes/') and '/native/' in name})


# What the WGSL compiler reads and writes while an application is built. None of it
# belongs in what an application ships: the application assembly carries the result.
EFFECT_BUILD_FILES = ('doroti-wgsl', 'doroti-wgsl.exe', 'effects.items', 'build-state.json', 'shader-assets.json',
                      'effect.sksl', 'Skia.g.cs', 'Parameters.g.cs', 'gpu-effects.rsp', 'gpu-effects.check.rsp')
EFFECT_BUILD_SUFFIXES = ('.wgsl', '.effect.json')


def without_cargo(environment):
    """The consumer's environment with every directory that offers Cargo or rustc taken off PATH."""
    kept = [entry for entry in environment.get('PATH', '').split(os.pathsep)
            if entry and not any(shutil.which(tool, path=entry) for tool in ('cargo', 'rustc', 'rustup'))]
    result = dict(environment) | dict(PATH=os.pathsep.join(kept))
    for name in [key for key in result if key.upper() in ('CARGO', 'CARGO_HOME', 'RUSTUP_HOME', 'RUSTC')]: del result[name]
    if any(shutil.which(tool, path=result['PATH']) for tool in ('cargo', 'rustc', 'rustup')):
        raise RuntimeError('Cargo is still reachable from the consumer environment')
    return result


def wgsl_compiler(package):
    """The compiler a Doroti.App.Sdk package carries, each binary held to the hash listed beside it."""
    with zipfile.ZipFile(package) as archive:
        names = set(archive.namelist())
        for name in ('tools/doroti-wgsl.version', 'tools/doroti-wgsl.sha256', 'tools/LICENSE.txt', 'tools/THIRD-PARTY-NOTICES.txt'):
            if name not in names: raise RuntimeError('Doroti.App.Sdk lacks ' + name)
        hosts = {}
        for line in archive.read('tools/doroti-wgsl.sha256').decode().splitlines():
            digest, _, name = line.partition('  ')
            if hashlib.sha256(archive.read('tools/' + name)).hexdigest() != digest:
                raise RuntimeError('Packaged WGSL compiler differs from its listed hash: ' + name)
            hosts[name.split('/')[0]] = digest
        binaries = {name for name in names if Path(name).name in ('doroti-wgsl', 'doroti-wgsl.exe')}
        if binaries != {'tools/' + host + '/doroti-wgsl' + ('.exe' if host.startswith('win-') else '') for host in hosts}:
            raise RuntimeError('Doroti.App.Sdk carries a WGSL compiler that its hash list does not name')
        return dict(version=archive.read('tools/doroti-wgsl.version').decode().strip(), hosts=hosts)


def effect_build_files(directory):
    return sorted(path.relative_to(directory).as_posix() for path in Path(directory).rglob('*')
                  if path.is_file() and (path.name in EFFECT_BUILD_FILES or path.name.endswith(EFFECT_BUILD_SUFFIXES)))


def consumer_compiler(dotnet, project, packages, command, label, cwd, env, extra=()):
    """Which compiler the generated application builds its effects with: the restored SDK package's, or nothing."""
    values = json.loads(command(label, [dotnet, 'msbuild', project, '-nologo', '-p:Configuration=Release', *extra,
        '-getProperty:DorotiWgslTool,_DorotiWgslToolSource,DorotiEffectRoot'], cwd=cwd, env=env))['Properties']
    if values['_DorotiWgslToolSource'] != 'package' or not Path(values['DorotiWgslTool']).resolve().is_relative_to(Path(packages).resolve()):
        raise RuntimeError('Consumer does not take the WGSL compiler from its restored Doroti.App.Sdk: ' + json.dumps(values))
    return dict(source=values['_DorotiWgslToolSource'], effectRoot=values['DorotiEffectRoot'],
                tool=Path(values['DorotiWgslTool']).resolve().relative_to(Path(packages).resolve()).as_posix())


def qualify_pristine_windows(dotnet, feed, hive, output, metadata, target_id, record, command):
    with tempfile.TemporaryDirectory(prefix='doroti-pristine-') as temp:
        scratch = Path(temp).resolve()
        if scratch.is_relative_to(ROOT):
            raise RuntimeError('The pristine consumer needs a temporary directory outside the repository')
        app = scratch / 'app'
        env = without_cargo(os.environ | dict(NUGET_PACKAGES=str(scratch / 'nuget'), NUGET_HTTP_CACHE_PATH=str(scratch / 'http'),
                                MSBUILDDISABLENODEREUSE='1', DOTNET_CLI_USE_MSBUILD_SERVER='0', UseSharedCompilation='false'))
        config = ET.Element('configuration')
        sources = ET.SubElement(config, 'packageSources')
        ET.SubElement(sources, 'clear')
        ET.SubElement(sources, 'add', key='candidate', value=str(feed))
        ET.SubElement(sources, 'add', key='nuget', value='https://api.nuget.org/v3/index.json')
        mapping = ET.SubElement(config, 'packageSourceMapping')
        for key, pattern in [('candidate', 'Doroti.*'), ('nuget', '*')]:
            ET.SubElement(ET.SubElement(mapping, 'packageSource', key=key), 'package', pattern=pattern)
        ET.ElementTree(config).write(scratch / 'NuGet.Config', encoding='utf-8', xml_declaration=True)
        command('pristine-create', [dotnet, 'new', 'doroti-app', '-n', 'MaterialApp', '-o', app,
                                    '--design', 'material', '--debug:custom-hive', hive], cwd=scratch, env=env)
        runner = app / json.loads((app / 'doroti-workspace.json').read_text())['platforms']['windows']['runner']
        destination = output / 'pristine-windows'
        aot_artifacts = '-p:ArtifactsPath=' + str(scratch / 'nativeaot')
        command('pristine-publish', [dotnet, 'publish', runner, '-c', 'Release', '-p:DorotiCompilationMode=NativeAot', aot_artifacts,
                                     '-o', destination], cwd=app, env=env)
        model = json.loads(command('pristine-profile', [dotnet, 'msbuild', runner, '-p:Configuration=Release',
            '-p:DorotiCompilationMode=NativeAot', aot_artifacts, '-getProperty:ProjectAssetsFile,NETCoreSdkVersion,TargetFramework,RuntimeIdentifier,PublishAot'], cwd=app, env=env))
        props = model['Properties']
        libraries = json.loads(Path(props['ProjectAssetsFile']).read_text())['libraries']
        expected = ET.parse(ROOT / 'packages/platforms/windowsappsdk/native/Doroti.NativeVersions.props')
        sdk_version = expected.findtext('.//DorotiMicrosoftWindowsAppSdkVersion')
        windows_graph = {identity: value for identity, value in (key.split('/') for key in libraries)
                         if identity.startswith('Microsoft.WindowsAppSDK') or identity == 'Microsoft.Web.WebView2'}
        for identity in ('Microsoft.WindowsAppSDK', 'Microsoft.WindowsAppSDK.InteractiveExperiences',
                         'Microsoft.WindowsAppSDK.Foundation', 'Microsoft.WindowsAppSDK.Runtime'):
            if windows_graph.get(identity) != sdk_version:
                raise RuntimeError('Pristine Windows dependency mismatch: ' + identity)
        if windows_graph.get('Microsoft.Web.WebView2') != expected.findtext('.//DorotiWebView2SdkVersion'):
            raise RuntimeError('Pristine WebView2 SDK dependency mismatch')
        if props['PublishAot'] != 'true' or not (destination / 'MaterialApp.Windows.exe').is_file():
            raise RuntimeError('Pristine NativeAOT publish did not produce the Windows executable')
        # The Material template has a WGSL effect: the app was built with the packaged
        # compiler, with Cargo out of reach, and ships none of what that step read or wrote.
        compiler = consumer_compiler(dotnet, app / 'MaterialApp.csproj', scratch / 'nuget', command, 'pristine-compiler', app, env)
        generated = sorted(path.name for path in (scratch / 'nativeaot').rglob('gpu-effects/*/effect.sksl'))
        if not (app / 'assets/shaders/aurora.wgsl').is_file() or not generated:
            raise RuntimeError('Pristine Material app generated no effect from its WGSL source')
        leaked = effect_build_files(destination)
        if leaked: raise RuntimeError('Pristine publish output holds effect build files: ' + ', '.join(leaked))
        record['pristineWindows'] = dict(wgslCompiler=compiler, cargoOnPath=False, effectBuildFilesInOutput=leaked)
        target_details = next(item for item in metadata.values() if item['id'] == target_id)
        for name, digest in target_details['nativeAssets'].items():
            if hashlib.sha256((destination / Path(name).name).read_bytes()).hexdigest() != digest:
                raise RuntimeError('Pristine native payload mismatch: ' + name)
        record['pristineWindows'] |= dict(profile={k: v for k, v in props.items() if k != 'ProjectAssetsFile'}, packages=windows_graph, nativeAssets=target_details['nativeAssets'],
                                          adapter='HwndExactCpp', executable='MaterialApp.Windows.exe')
        identity = ET.parse(app / 'Directory.Build.props')
        version = identity.findtext('.//ApplicationDisplayVersion') + '.' + identity.findtext('.//ApplicationVersion')
        bundle = output / ('MaterialApp-' + version + '.msix')
        command('pristine-bundle', ['pwsh', '-NoProfile', '-File', ROOT / 'Doroti/eng/new-windows-candidate-bundle.ps1',
            '-PublishDirectory', destination, '-Executable', 'MaterialApp.Windows.exe',
            '-Identity', identity.findtext('.//ApplicationId'), '-Version', version, '-Output', bundle])
        record['windowsInstaller'] = dict(file=bundle.name, sha256=hashlib.sha256(bundle.read_bytes()).hexdigest(),
                                          version=version, signing='unsigned', cleanMachineUpgrade='notVerified')
        example = scratch / 'file-picker'
        command('file-picker-create', [dotnet, 'new', 'doroti-app', '-n', 'PickerApp', '-o', example,
            '--design', 'material', '--filePicker', 'true', '--debug:custom-hive', hive], cwd=scratch, env=env)
        command('file-picker-publish', [dotnet, 'publish', example / 'windows/PickerApp.Windows.csproj',
            '-c', 'Release', '-o', output / 'file-picker-windows'], cwd=example, env=env)
        unsupported = scratch / 'unsupported-picker'
        command('unsupported-create', [dotnet, 'new', 'console', '-f', 'net10.0', '--no-restore', '-o', unsupported],
                cwd=scratch, env=env)
        shutil.copy2(ROOT / 'Doroti/eng/probes/UnsupportedFilePicker.cs', unsupported / 'Program.cs')
        plugin = next(item for item in metadata.values() if item['id'] == 'Doroti.Plugins')
        command('unsupported-reference', [dotnet, 'add', 'package', plugin['id'], '--version', plugin['version'],
                                          '--no-restore'], cwd=unsupported, env=env)
        command('unsupported-picker', [dotnet, 'run', '-c', 'Release'], cwd=unsupported, env=env)

        testbed = ROOT / 'samples/DorotiTestbedApp/windowsappsdk/DorotiTestbedApp.WindowsAppSdk.csproj'
        testbed_artifacts = '-p:ArtifactsPath=' + str(scratch / 'testbed-build')
        publish = scratch / 'testbed-publish'
        command('testbed-windows-publish', [dotnet, 'publish', testbed, '-c', 'Release', testbed_artifacts,
            '-p:DorotiCompilationMode=NativeAot', '-o', publish], cwd=ROOT, env=env)
        receipt = json.loads(command('testbed-windows-profile', [dotnet, 'msbuild', testbed, '-p:Configuration=Release',
            testbed_artifacts, '-p:DorotiCompilationMode=NativeAot', '-getProperty:ProjectAssetsFile,PublishAot'], cwd=ROOT, env=env))
        assets = json.loads(Path(receipt['Properties']['ProjectAssetsFile']).read_text())['libraries']
        for identity, version in windows_graph.items():
            if identity + '/' + version not in assets:
                raise RuntimeError('Windows Testbed dependency differs from generated app: ' + identity)
        for name, digest in target_details['nativeAssets'].items():
            if hashlib.sha256((publish / Path(name).name).read_bytes()).hexdigest() != digest:
                raise RuntimeError('Windows Testbed native payload differs from generated app: ' + name)
        record['pristineWindows']['testbedMatches'] = True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dotnet', default='dotnet')
    parser.add_argument('--workspace', type=Path, default=TEMPLATE / 'doroti-workspace.json')
    parser.add_argument('--targets', nargs='+', default=['windows', 'web'])
    parser.add_argument('--design', choices=['widgets', 'material', 'cupertino'], default='widgets')
    parser.add_argument('--core-version', default='0.4.3-beta')
    parser.add_argument('--material-version', default='1.0.0-alpha.1')
    parser.add_argument('--cupertino-version', default='1.0.0-alpha.1')
    parser.add_argument('--provider-version', action='append', default=[], metavar='PROVIDER=VERSION')
    parser.add_argument('--web-font-preset', choices=['Default', 'Offline'], default='Offline')
    parser.add_argument('--pristine-windows', action='store_true',
                        help='Publish an unmodified generated Material app outside the repository from an empty package cache.')
    parser.add_argument('--output', type=Path)
    parser.add_argument('--build-root', type=Path, help='Optional disposable build cache; published candidate payloads remain separate and immutable.')
    args = parser.parse_args()
    if args.pristine_windows and ('windows' not in args.targets or args.design != 'material'):
        parser.error('--pristine-windows requires --targets windows and --design material')
    overrides = {}
    for entry in args.provider_version:
        if entry.count('=') != 1: parser.error('--provider-version uses provider=version')
        provider, version = entry.split('=')
        if provider in overrides: parser.error('Duplicate provider version: ' + provider)
        overrides[provider] = version
    for version in [args.core_version, args.material_version, args.cupertino_version, *overrides.values()]:
        if not re.fullmatch(r'[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?', version): parser.error('Invalid NuGet version: ' + version)
    workspace_path = args.workspace.resolve()
    workspace = json.loads(workspace_path.read_text(encoding='utf-8-sig'))
    if workspace.get('schemaVersion') != 'doroti.workspace/v2': parser.error('Expected workspace v2')
    if len(set(args.targets)) != len(args.targets) or any(alias not in workspace['platforms'] for alias in args.targets): parser.error('Targets must be unique declared workspace aliases')
    output = (args.output or ROOT / 'Doroti/artifacts/release' / (args.core_version + '-' + uuid.uuid4().hex[:8])).resolve()
    if output.exists() and any(output.iterdir()): parser.error('Output must be empty; candidates are never overwritten')
    output.mkdir(parents=True, exist_ok=True)
    feed = output / 'packages'; feed.mkdir()
    run = ROOT / 'Doroti/artifacts/release-candidate' / uuid.uuid4().hex
    run.mkdir(parents=True)
    # Isolate candidates from a running workspace tool and keep Android aapt2
    # resource paths short on Windows. Each candidate owns its build outputs.
    build_root = (args.build_root or ROOT / 'Doroti/artifacts/rc' / run.name[:8]).resolve()
    if not build_root.is_relative_to(ROOT / 'Doroti/artifacts'):
        parser.error('Build cache must be under Doroti/artifacts.')
    record = dict(schemaVersion='doroti.release-candidate/v2', version=args.core_version,
                  versions=dict(core=args.core_version, material=args.material_version, cupertino=args.cupertino_version, providers={}),
                  targets=args.targets, design=args.design, configuration='Release', status='running', checks=[],
                  sourceRevision=subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=ROOT, text=True).strip(),
                  sourceWorkspace=str(workspace_path), buildArtifacts=str(build_root), signing='notVerified', cleanMachineInstall='notVerified',
                  physicalInput='notVerified', investigationDirectory=str(run))

    def command(label, arguments, cwd=ROOT, env=None):
        print('Running ' + label, flush=True)
        with (run / (label + '.log')).open('w', encoding='utf-8') as log:
            result = subprocess.run([sys.executable, str(ROOT / 'Doroti/eng/run-with-timeout.py'), '--timeout', '1200', *map(str, arguments)],
                                    cwd=cwd, env=env, stdout=log, stderr=subprocess.STDOUT)
        text = (run / (label + '.log')).read_text(encoding='utf-8-sig', errors='replace')
        if result.returncode: raise RuntimeError(label + ': ' + text[-10000:])
        record['checks'].append(label)
        return text

    try:
        # Discover declared roots, then use actual MSBuild evaluation for every graph/version decision.
        paths = subprocess.check_output(['rg', '--files', 'Doroti/src', 'packages', '-g', '*.csproj', '-g', '!**/obj/**', '-g', '!**/bin/**'], cwd=ROOT, text=True).splitlines()
        index = {}
        for name in paths:
            project = (ROOT / name).resolve()
            ids = list(ET.parse(project).iter('PackageId'))
            index.setdefault(ids[0].text if ids else project.stem, []).append(project)
        def source_project(identity):
            matches = index.get(identity, [])
            if len(matches) != 1: raise RuntimeError('Package source root is missing or ambiguous: ' + identity)
            return matches[0]
        properties = ['-p:DorotiCoreVersion=' + args.core_version, '-p:DorotiMaterialVersion=' + args.material_version,
                      '-p:DorotiCupertinoVersion=' + args.cupertino_version, '-p:ArtifactsPath=' + str(build_root / 'source')]
        if 'windows' in args.targets:
            properties.append('-p:DorotiBuildNativeFromSource=true')
        roots = [(source_project(identity), None) for identity in ('Doroti.Framework.Widgets', 'Doroti.Plugins', 'Doroti.App.Sdk', 'Doroti.Runner.Sdk')]
        if args.design != 'widgets': roots.append((source_project('Doroti.' + args.design.title()), None))
        selected = {}; profiles = {}
        for alias in args.targets:
            platform = workspace['platforms'][alias]
            declaration = platform['providerManifest']
            if declaration.startswith('nuget:'):
                tool = source_project(declaration[6:]); manifest_path = tool.parent / 'doroti-provider.json'
            else:
                manifest_path = (workspace_path.parent / declaration).resolve()
                tool = source_project(Path(json.loads(manifest_path.read_text())['tool']['assembly']).stem)
            descriptor = json.loads(manifest_path.read_text(encoding='utf-8-sig'))
            if descriptor['schemaVersion'] != 'doroti.platform-provider/v1' or descriptor['id'] != platform['provider']: raise RuntimeError('Provider identity mismatch: ' + alias)
            profile = descriptor['profiles'][platform['profile']]
            host = 'windows' if sys.platform == 'win32' else 'macos' if sys.platform == 'darwin' else 'linux'
            if host not in profile['hostOperatingSystems']: raise RuntimeError('Unavailable provider host: ' + alias)
            if 'publish' not in profile['operations']: raise RuntimeError('Provider profile has no publish operation: ' + alias)
            if platform['provider'] in profiles and profiles[platform['provider']] != platform['profile']: raise RuntimeError('Qualify each provider profile in a separate run')
            profiles[platform['provider']] = platform['profile']
            version_file = tool.parent.parent / 'Version.props'
            version_property = next(node.tag for group in ET.parse(version_file).getroot() for node in group if node.tag.startswith('Doroti') and node.tag.endswith('Version'))
            version = overrides.get(platform['provider'], descriptor['version'])
            property_value = '-p:' + version_property + '=' + version
            if property_value not in properties: properties.append(property_value)
            record['versions']['providers'][platform['provider']] = version
            target = source_project(platform['targetPackage'])
            selected[alias] = dict(platform=platform, descriptor=descriptor, target=target, tool=tool)
            roots.extend([(target, platform), (tool, None)])
        if set(overrides) - set(profiles): raise RuntimeError('Version override for an unselected provider')
        graph = {}
        def visit(project, platform=None):
            project = project.resolve()
            if project in graph: return
            profile_properties = []
            sdk_directory = ROOT
            if platform and platform['target'] == 'iOS' and platform['targetFramework'].startswith('net11.'):
                sdk_directory = TEMPLATE / 'ios'
            if platform:
                provider_root = next(item['tool'].parent.parent for item in selected.values()
                                     if item['platform']['provider'] == platform['provider'])
                if project.is_relative_to(provider_root):
                    # A RID declared inside the target project is not a global
                    # restore input. Its multi-target Host otherwise restores
                    # every OS workload while packing a single Apple profile.
                    profile_properties.append('-p:RuntimeIdentifier=' + platform['runtimeIdentifier'])
                    if platform['target'] == 'iOS':
                        profile_properties.append('-p:DorotiIosTargetFramework=' + platform['targetFramework'])
            if platform and list(ET.parse(project).iter('TargetFrameworks')):
                profile_properties = [*profile_properties, '-p:TargetFramework=' + platform['targetFramework']]
                if not any(value.startswith('-p:RuntimeIdentifier=') for value in profile_properties):
                    profile_properties.append('-p:RuntimeIdentifier=' + platform['runtimeIdentifier'])
            model = json.loads(command('evaluate-' + project.stem, [args.dotnet, 'msbuild', project, '-nologo',
                '-getProperty:PackageId,PackageVersion,Version,TargetFramework,TargetFrameworks,IsPackable', '-getItem:ProjectReference', *properties, *profile_properties], cwd=sdk_directory))
            graph[project] = (model, profile_properties, sdk_directory)
            for reference in model['Items']['ProjectReference']: visit(Path(reference['FullPath']), platform)
        for project, platform in roots: visit(project, platform)
        digest = hashlib.sha256()
        for name in sorted(set(subprocess.check_output(['git', 'ls-files', '-co', '--exclude-standard', '-z'], cwd=ROOT).decode().split('\0'))):
            path = ROOT / name
            if (name.startswith(('Doroti/src/', 'packages/', 'Doroti/eng/', 'Doroti/templates/', 'tools/Doroti.IconTools/',
                                 'tools/Doroti.Wgsl/', 'samples/DorotiTestbedApp/', 'Doroti/Directory.'))
                    or name in ('global.json', 'Doroti/global.json')) and path.is_file():
                digest.update(name.encode()); digest.update(path.read_bytes())
        record['sourceTreeSha256'] = digest.hexdigest()
        record['evaluatedProjects'] = {str(path.relative_to(ROOT)): model['Properties'] for path, (model, _, _) in graph.items()}
        for project, _ in roots:
            _, profile_properties, sdk_directory = graph[project]
            command('build-' + project.stem, [args.dotnet, 'build', project, '-c', 'Release', '--nologo', *properties, *profile_properties], cwd=sdk_directory)
        for project, (model, profile_properties, sdk_directory) in graph.items():
            if model['Properties']['IsPackable'] != 'true': continue
            if profile_properties: command('build-profile-' + project.stem, [args.dotnet, 'build', project, '-c', 'Release', *properties, *profile_properties], cwd=sdk_directory)
            command('pack-' + project.stem, [args.dotnet, 'pack', project, '-c', 'Release', '--no-build', '-o', feed, *properties, *profile_properties], cwd=sdk_directory)
        command('pack-template', [args.dotnet, 'pack', TEMPLATE.parent.parent / 'Doroti.Templates.csproj', '-c', 'Release', '-o', feed, *properties])
        metadata = {path.name: package_metadata(path) for path in feed.glob('*.nupkg')}
        record['packageDetails'] = metadata
        # One package brings the compiler, and only as a build tool. No other package carries
        # it or an effect's sources; the template is where an application's own sources start.
        record['wgslCompiler'] = wgsl_compiler(next(feed.glob('Doroti.App.Sdk.*.nupkg')))
        build_host = ('win' if sys.platform == 'win32' else 'osx' if sys.platform == 'darwin' else 'linux') + '-' + \
            ('arm64' if host_platform.machine().lower() in ('arm64', 'aarch64') else 'x64')
        if build_host not in record['wgslCompiler']['hosts']: raise RuntimeError('Doroti.App.Sdk carries no WGSL compiler for ' + build_host)
        record['wgslCompiler']['hostsNotPacked'] = sorted(set(('win-x64', 'win-arm64', 'osx-x64', 'osx-arm64', 'linux-x64', 'linux-arm64'))
                                                          - set(record['wgslCompiler']['hosts']))
        for package in feed.glob('*.nupkg'):
            if package.name.startswith(('Doroti.App.Sdk.', 'Doroti.Templates.')): continue
            with zipfile.ZipFile(package) as archive:
                stray = [name for name in archive.namelist() if Path(name).name in EFFECT_BUILD_FILES or name.endswith(EFFECT_BUILD_SUFFIXES)]
            if stray: raise RuntimeError(package.name + ' carries effect build files: ' + ', '.join(stray))
        versions = {item['id']: item['version'] for item in metadata.values()}
        for alias, item in selected.items():
            package = next(value for value in metadata.values() if value['id'] == item['platform']['targetPackage'])
            manifest = package['manifests']['doroti/doroti-target-manifest.json']
            if manifest['schemaVersion'] != 'doroti.target-package/v2' or manifest['packageVersion'] != package['version'] or manifest['providerVersion'] != record['versions']['providers'][item['platform']['provider']]: raise RuntimeError('Packaged target identity/version mismatch: ' + alias)
            if item['platform']['target'] == 'iOS' and (manifest['targetFramework'] != item['platform']['targetFramework'] or manifest['rid'] != item['platform']['runtimeIdentifier']):
                raise RuntimeError('Packaged target TFM/RID mismatch: ' + alias)
        hive = run / 'template-hive'; consumer = run / 'consumer'
        command('template-install', [args.dotnet, 'new', 'install', feed / ('Doroti.Templates.' + versions['Doroti.Templates'] + '.nupkg'), '--debug:custom-hive', hive])
        if args.pristine_windows:
            qualify_pristine_windows(args.dotnet, feed, hive, output, metadata, selected['windows']['platform']['targetPackage'],
                                     record, command)
        command('template-create', [args.dotnet, 'new', 'doroti-app', '-n', 'CandidateApp', '-o', consumer, '--design', args.design, '--debug:custom-hive', hive])
        for path in consumer.rglob('*.csproj'):
            text = path.read_text(encoding='utf-8-sig')
            for identity, version in versions.items():
                text = re.sub(r'(\b(?:Include|Update|Name)="' + re.escape(identity) + r'"[^>]*\bVersion=")[^"]+', lambda match: match[1] + version, text)
                text = re.sub(re.escape(identity) + r'/[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?', identity + '/' + version, text)
            path.write_text(text, encoding='utf-8')
        if args.design == 'material':
            # Pin the selected compatible Cupertino candidate explicitly. Its range
            # minimum may belong to another release that is absent from this private feed.
            app_project = consumer / 'CandidateApp.csproj'
            app_project.write_text(app_project.read_text().replace('</Project>',
                f'<ItemGroup><PackageReference Include="Doroti.Cupertino" Version="{args.cupertino_version}" /></ItemGroup></Project>'))
        for name in ('Directory.Build.targets', 'Directory.Packages.props'): (consumer / name).write_text('<Project />', encoding='utf-8')
        # Preserve generated identity/version while blocking parent repository imports.
        consumer_props = ET.parse(consumer / 'Directory.Build.props').getroot()
        ET.SubElement(ET.SubElement(consumer_props, 'PropertyGroup'), 'ArtifactsPath').text = str(build_root / 'consumer')
        ET.ElementTree(consumer_props).write(consumer / 'Directory.Build.props', encoding='utf-8', xml_declaration=True)
        (consumer / 'NuGet.Config').write_text(f'<configuration><packageSources><clear/><add key="candidate" value="{feed}"/><add key="nuget" value="https://api.nuget.org/v3/index.json"/></packageSources><packageSourceMapping><packageSource key="candidate"><package pattern="Doroti.*"/></packageSource><packageSource key="nuget"><package pattern="*"/></packageSource></packageSourceMapping></configuration>', encoding='utf-8')
        generated = json.loads((consumer / 'doroti-workspace.json').read_text())
        generated_platforms = {}
        for alias, item in selected.items():
            matches = [value for value in generated['platforms'].values() if value['target'] == item['platform']['target']
                       and value['provider'] == item['platform']['provider'] and value['backend'] == item['platform']['backend']]
            if len(matches) != 1: raise RuntimeError('Template runner mapping is missing or ambiguous: ' + alias)
            generated_platforms[alias] = {**item['platform'], 'runner': matches[0]['runner'],
                                          'providerManifest': 'nuget:' + item['tool'].stem}
        generated['platforms'] = generated_platforms
        (consumer / 'doroti-workspace.json').write_text(json.dumps(generated, indent=2) + '\n')
        for alias, item in selected.items():
            if item['platform']['target'] == 'macOS':
                runner = consumer / generated['platforms'][alias]['runner']
                runner.write_text(runner.read_text().replace('</PropertyGroup>',
                    '<DorotiDesktopProject>../desktop/CandidateApp.Desktop.csproj</DorotiDesktopProject>'
                    '<DorotiDesktopStartupType>CandidateApp.Desktop.DesktopStartup</DorotiDesktopStartupType>'
                    '</PropertyGroup>', 1))
        environment = without_cargo(os.environ | dict(NUGET_PACKAGES=str(run / 'nuget'), NUGET_HTTP_CACHE_PATH=str(run / 'http-cache')))
        record['runtime'] = {}
        for alias, item in selected.items():
            runner = consumer / generated['platforms'][alias]['runner']
            sdk_directory = consumer
            if item['platform']['target'] == 'iOS' and item['platform']['targetFramework'].startswith('net11.'):
                sdk_directory = runner.parent
            publish_properties = ['-p:PublishTrimmed=false', '-p:RunAOTCompilation=false']
            if any('-' + platform in item['platform']['targetFramework'] for platform in ('macos', 'maccatalyst', 'ios')):
                # Apple SDKs require the trim pipeline even for an untrimmed
                # JIT candidate. Copy mode retains assemblies without lying to
                # the SDK about whether its pipeline runs.
                publish_properties = ['-p:PublishTrimmed=true', '-p:TrimMode=copy',
                                      '-p:LinkMode=None', '-p:MtouchLink=None', '-p:RunAOTCompilation=false']
            if item['platform']['runtimeIdentifier'] == 'browser-wasm': publish_properties.append('-p:DorotiWebFontPreset=' + args.web_font_preset)
            publish_properties += ['-p:TargetFramework=' + item['platform']['targetFramework'],
                                   '-p:RuntimeIdentifier=' + item['platform']['runtimeIdentifier']]
            record.setdefault('publishProperties', {})[alias] = publish_properties
            command('publish-' + alias, [args.dotnet, 'publish', runner, '-c', 'Release', '-o', output / alias, *publish_properties], cwd=sdk_directory, env=environment)
            evaluated = json.loads(command('consumer-profile-' + alias, [args.dotnet, 'msbuild', runner, '-nologo',
                '-p:Configuration=Release', *publish_properties,
                '-getProperty:ProjectAssetsFile,TargetFramework,RuntimeIdentifier,TargetPlatformVersion,TargetPlatformMinVersion,UseMonoRuntime,PublishAot,TrimMode,LinkMode,MtouchLink,ApplicationId,ApplicationDisplayVersion,ApplicationVersion'],
                cwd=sdk_directory, env=environment))['Properties']
            record.setdefault('consumerProfiles', {})[alias] = evaluated
            leaked = effect_build_files(output / alias)
            if leaked: raise RuntimeError('Published ' + alias + ' output holds effect build files: ' + ', '.join(leaked))
            if args.design == 'material':
                # Only the Material template has an effect. The packaged compiler made it, and
                # the application assembly carries the program and the list that registers it.
                effects = record.setdefault('consumerEffects', dict(cargoOnPath=False, effectBuildFilesInOutput=[]))
                effects.setdefault('wgslCompiler', consumer_compiler(args.dotnet, consumer / 'CandidateApp.csproj', run / 'nuget',
                    command, 'consumer-compiler', consumer, environment))
                assemblies = [path for path in (output / alias).rglob('CandidateApp.dll')]
                for assembly in assemblies:
                    data = assembly.read_bytes()
                    for resource in (b'Doroti.Generated.ShaderAssets.json', b'Doroti.Shaders.aurora.sksl'):
                        if resource not in data: raise RuntimeError(alias + ' application assembly lacks ' + resource.decode())
                effects.setdefault('assembliesChecked', {})[alias] = len(assemblies)
            assets = json.loads(Path(evaluated['ProjectAssetsFile']).read_text())
            for value in assets['libraries'].values():
                if value['type'] == 'project' and not (runner.parent / value['msbuildProject']).resolve().is_relative_to(consumer.resolve()):
                    raise RuntimeError('Consumer references a project outside its generated workspace')
            record['runtime'][alias] = 'notVerified'
        record['packages'] = {name: value['sha256'] for name, value in metadata.items()}
        record['artifacts'] = {alias: {path.relative_to(output / alias).as_posix(): hashlib.sha256(path.read_bytes()).hexdigest()
                              for path in (output / alias).rglob('*') if path.is_file()} for alias in args.targets}
        record['status'] = 'PASS: independent local packages and NuGet-only template publish; runtime not verified'
        record['verifiedUtc'] = datetime.now(timezone.utc).isoformat()
        print(record['status'], flush=True)
    except BaseException as error:
        record['status'] = 'FAILED'; record['error'] = str(error)
        raise
    finally:
        (output / 'candidate.json').write_text(json.dumps(record, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
        print('Candidate: ' + str(output), flush=True)
