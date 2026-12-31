"""Package the local Release generator and .NET browser runtime into a single offline file."""
import argparse
import base64
import gzip
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

import yaml

here = Path(__file__).resolve().parent
root = here.parents[2]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('output', type=Path)
parser.add_argument('--bin', type=Path, default=root / 'bin/Content.Server')
args = parser.parse_args()

with (root / 'Resources/Prototypes/_Moshpit/structures.yml').open() as source:
    structures = yaml.safe_load(source)
layout = next(p['infiniteLayout'] for p in structures if p['type'] == 'structurePreview')
preset = next(p for p in structures if p['id'] == layout)
width, height = map(int, preset['size'].split(','))
settings = dict(width=width, height=height, targetRooms=preset['targetRooms'], entrances=preset['entrances'],
                minRoom=preset.get('minRoom', 4), maxRoom=preset.get('maxRoom', 8),
                annexChance=round(100*preset.get('annexChance', 0)), recess=preset.get('recess', 0),
                **{'Partition': 0, **preset['layoutWeights']}, deck=len(preset['rooms']))

arrangements = yaml.safe_load((root / 'Resources/Prototypes/_Moshpit/arrangements.yml').read_text())
used = {name for room in preset['rooms'] for name in room.get('layouts', [])}
props = {a['id']: a['props'] for a in arrangements if a['type'] == 'roomArrangement'}
catalogue = dict(rooms=preset['rooms'], supplies=preset['supplies'], doors=preset['doorChance'],
                 layouts={name: props[name] for name in sorted(used)})

# Expand the lab's larger layouts into the same offsets as the game arrangements.
# Limit the palette to fixtures already in the embedded layout and its rooms.
fixtures = {item['entity'] for group in catalogue['layouts'].values() for item in group}
fixtures.update(fixture for room in preset['rooms'] for fixture in room['fixtures'])
catalogue['large'] = {room['theme']: [] for room in preset['rooms']}
for layout in yaml.safe_load((here / 'large-layouts.yml').read_text()):
    name = layout['name']
    if name in catalogue['layouts']:
        raise ValueError(f'Duplicate Room Lab layout {name}')
    rows = layout['rows']
    if not rows or not rows[0] or any(len(row) != len(rows[0]) for row in rows):
        raise ValueError(f'Invalid Room Lab layout dimensions for {name}')
    group = []
    for y, row in enumerate(reversed(rows)):
        for x, symbol in enumerate(row):
            if symbol == '.':
                continue
            facing = 'v>^<'.find(symbol)
            entity = layout['chair'] if facing >= 0 else layout['symbols'][symbol]
            if entity not in fixtures:
                raise ValueError(f'Unknown Room Lab fixture {entity} in {name}')
            group.append(dict(entity=entity, offset=f'{x},{y}', facing=max(0, facing)))
    # A fully enclosed gap fails every placement's walkability check.
    gaps = {(x, y) for y, row in enumerate(rows) for x, cell in enumerate(row) if cell == '.'}
    edge = [(x, y) for x, y in gaps if x in (0, len(rows[0]) - 1) or y in (0, len(rows) - 1)]
    while edge:
        x, y = edge.pop()
        if (x, y) in gaps:
            gaps.remove((x, y))
            edge.extend(((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)))
    if gaps or not group:
        raise ValueError(f'Unusable Room Lab layout {name}, check for enclosed floor or missing furniture')
    catalogue['layouts'][name] = group
    catalogue['large'][layout['theme']].append(name)

with tempfile.TemporaryDirectory() as work:
    project = Path(work)
    for path in (here / 'RoomLab.csproj', here / 'Program.cs', root / 'global.json'):
        shutil.copy(path, project)
    libs = project / 'libs'
    libs.mkdir()
    # The WebAssembly pack expects assemblies without the server's desktop symbols.
    for assembly in args.bin.glob('*.dll'):
        (libs / assembly.name).symlink_to(assembly.resolve())
    subprocess.run(['dotnet', 'publish', '-c', 'Release', '-nr:false'], cwd=project, check=True)
    framework = project / 'bin/Release/net10.0/publish/wwwroot/_framework'
    files = {}
    for path in sorted(framework.iterdir()):
        if path.suffix not in ('.js', '.wasm', '.dll'):
            continue
        data = path.read_bytes()
        if path.suffix == '.js':
            # Blob modules have no base URL for resolving relative paths. The resource
            # loader maps each name to in-memory bytes before any fetch takes place.
            data = data.replace(b'import.meta.url', f'"file:///roomlab/{path.name}"'.encode())
        files[path.name] = base64.b64encode(gzip.compress(data, mtime=0)).decode()
    assert 'RoomLab.dll' in files and 'dotnet.js' in files
    packages = json.loads((project / 'obj/project.assets.json').read_text())
    dependency = next(d for d in packages['project']['frameworks']['net10.0']['downloadDependencies']
                      if d['name'] == 'Microsoft.NETCore.App.Runtime.Mono.browser-wasm')
    runtime = dependency['name'].lower() + '/' + dependency['version'][1:].split(',')[0]
    dotnet = next(Path(folder)/runtime for folder in packages['packageFolders'] if (Path(folder)/runtime).is_dir())
    licenses = [root / 'LICENSE.TXT', root / 'RobustToolbox/LICENSE-MIT.TXT', dotnet / 'LICENSE.TXT',
                dotnet / 'THIRD-PARTY-NOTICES.TXT']
    licenses += [root / 'RobustToolbox' / name for name in ('legal.md', 'LICENSE-MPL-2.0.TXT', 'LICENSE-GPLv3.TXT')]
    if 'SixLabors.ImageSharp.dll' in files:
        deps = json.loads((args.bin / 'Content.Moshpit.Server.deps.json').read_text())
        package = next(name.lower() for name in deps['libraries'] if name.startswith('SixLabors.ImageSharp/'))
        cache = Path(os.environ.get('NUGET_PACKAGES', Path.home()/'.nuget/packages'))
        licenses.append(next(folder/package/'LICENSE' for folder in (cache, Path.home()/'.nuget/packages')
                             if (folder/package/'LICENSE').is_file()))
    notices = '\n\n'.join(path.read_text(encoding='utf-8-sig') for path in licenses)
    if 'SharpZstd.Interop.dll' in files:
        notices += '\n\nSharpZstd.Interop — MIT License, Copyright © TechPizza\n'
        notices += (root / 'LICENSE.TXT').read_text().split('\n', 4)[-1]
    page = (here / 'index.html').read_text().replace('"__DEFAULTS__"', json.dumps(settings))
    page = page.replace('"__NOTICES__"', json.dumps(notices).replace('<', r'\u003c'))
    page = page.replace('"__CATALOGUE__"', json.dumps(catalogue).replace('<', r'\u003c'))
    for name in ('growth', 'diffusion', 'biomes', 'preview'):
        page = page.replace('/*__' + name.upper() + '__*/', (here / (name + '.js')).read_text())
    page = page.replace('"__ASSETS__"', json.dumps(files, separators=(',', ':')))
    args.output.write_text(page)
    print(args.output)
