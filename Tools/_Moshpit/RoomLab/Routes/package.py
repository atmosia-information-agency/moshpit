"""Package the measured walks and draw tables into an offline loot browser."""

import argparse
import csv
import json
from pathlib import Path


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('directory', type=Path)
parser.add_argument('output', type=Path)
parser.add_argument('--items', type=Path, help='Optional items.tsv from the SS14 review index')
args = parser.parse_args()
source = json.loads((args.directory / 'index.json').read_text())
loot = source['loot']
entries = []
regular = {}
bonuses = {}


def register(pool, theme, tier, chance):
    total = sum(row['weight'] for row in pool)
    for row in pool:
        key = row.get('name') if tier == 'Jackpot' else (theme, tier, tuple(row['items']))
        lookup = bonuses if tier == 'Jackpot' else regular
        if key in lookup:
            raise ValueError(f'Ambiguous bundle {key}')
        lookup[key] = len(entries)
        entries.append(dict(theme=theme, tier=tier, name=row.get('name'), items=row['items'],
                            odds=chance * row['weight'] / total))


for department in loot['ordinary']:
    register(loot['ordinary'][department], department, 'ordinary', 1 - loot['alternativeChance'])
    register(loot['alternatives'][department], department, 'alternatives', loot['alternativeChance'])
register(loot['jackpots'], 'Any', 'Jackpot', loot['jackpotChance'])

names = {item: item for entry in entries for item in entry['items']}
if args.items:
    with args.items.open(newline='') as stream:
        for row in csv.DictReader(stream, delimiter='\t'):
            if row['id'] in names and row['name']:
                names[row['id']] = row['name']
# Distinguish visually identical syringes and stack sizes, including the
# Long March prototypes added since the offline catalogue was assembled.
for item, label in {
    'MarchGauze5': 'gauze (5)', 'MarchBrutepack5': 'brute pack (5)', 'MarchOintment5': 'ointment (5)',
    'SyringeSaline': 'saline syringe', 'SyringeTranexamicAcid': 'tranexamic acid syringe',
    'SyringeBicaridine': 'bicaridine syringe', 'SyringeDermaline': 'dermaline syringe',
    'SyringeInaprovaline': 'inaprovaline syringe', 'DrinkWaterBottleFull': 'full water bottle',
    'ClothingShoesChameleonNoSlips': 'no-slip chameleon shoes', 'RCDEmpty': 'empty RCD',
    'WeaponCapacitorRecharger': 'weapon recharger', 'ClothingEyesHudMedical': 'medical HUD',
}.items():
    if item in names:
        names[item] = label
for item in names:
    if item.endswith(('10', '5')) and names[item] != item and item.startswith(('Sheet', 'Material', 'Part', 'Cable', 'Inflatable')):
        names[item] += ' (10)' if item.endswith('10') else ' (5)'

routes = []
for seed in source['seeds']:
    data = json.loads((args.directory / f'{seed}.json').read_text())
    path = data['path']
    if (data['seed'] != seed or data['steps'] != len(path) or data['floor'][0] != len(path) + 1
            or path.count('E') - path.count('W') != data['x'] or path.count('N') - path.count('S') != data['y']):
        raise ValueError(f'Invalid path for seed {seed}')
    seen = set()
    finds = []
    for find in data['finds']:
        position = (find['x'], find['y'])
        if position in seen or not 0 <= find['depth'] < len(data['floor']):
            raise ValueError(f'Invalid find at {position} for seed {seed}')
        seen.add(position)
        index = regular[find['theme'], find['tier'], tuple(find['items'])]
        bonus = bonuses[find['jackpot']] if 'jackpot' in find else None
        finds.append([*position, find['depth'], index, bonus])
    routes.append(dict(seed=seed, path=path, floor=data['floor'], finds=finds))

payload = dict(routes=routes, entries=entries, names=names, hash=source['hash'], distance=source['distance'],
               worktop=loot['chance'], alternative=loot['alternativeChance'], jackpot=loot['jackpotChance'])
template = Path(__file__).with_name('report.html').read_text()
args.output.write_text(template.replace('__SURVEY__', json.dumps(payload, separators=(',', ':')).replace('<', r'\u003c')))
print(f'{len(routes)} routes, {len(entries)} bundles, {len(names)} item IDs in {args.output}')
