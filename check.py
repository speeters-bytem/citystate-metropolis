"""Check every service building and every neighbourhood, not only the city averages.

python check.py            all problems
python check.py --all      every service building and neighbourhood
A service gives full quality up to its capacity and none at twice its capacity (the game shows it in red then).
Capacity comes from the game (version 0.6 of the mod), or is estimated as workers x places per worker."""
import json
import pathlib
import sys
import bridge

PLACES = {'Elementary': 10, 'HighSchool': 12, 'University': 4, 'Hospital': 0.5, 'Police': 300}
# Monthly cost per job and per building, before the wage index
COST = {'Elementary': (10, 100), 'HighSchool': (18, 400), 'University': (40, 2000), 'Hospital': (60, 1000), 'Police': (40, 600),
        'Gas': (100, 500), 'Pump': (100, 100), 'Landfill': (15, 25)}
WORKERS_PER_BLOCK = {'Elementary': 2, 'HighSchool': 2, 'University': 1, 'Hospital': 2, 'Police': 2, 'Gas': 1, 'Pump': 1, 'Landfill': 0.5}
HOMES = ('LC', 'MC', 'UC')
LIMITS = {'health': 60, 'education': 45, 'security': 60, 'airQuality': 60, 'environment': 45, 'qualityOfLife': 60, 'landValue': 35}


def monthly(state, service, jobs):
    """What a service building costs a month, with all its jobs filled. Every building has a fixed part, so a few large ones cost less than many small ones."""
    worker, building = COST[service]
    return (jobs * worker + building) * max(1, state['scores']['Productivity'] / 60)


def services(lots):
    rows = []
    for lot in lots:
        if lot['service'] in PLACES and lot['state'] == 'Built':
            places = lot.get('capacity') or lot['workers'] * PLACES[lot['service']]
            rows.append((lot['residents'] / places if places else 9.99, lot['service'], round(places), lot['residents'], lot['workers'], lot['jobs'], [round(lot['center'][0]), round(lot['center'][2])]))
    return sorted(rows, reverse=True, key=lambda row: row[0])


def areas(lots, size=200):
    found = {}
    for lot in lots:
        if lot['estate'] in HOMES and lot['residents']:
            key = (round(lot['center'][0] / size) * size, round(lot['center'][2] / size) * size)
            area = found.setdefault(key, {'people': 0, **{name: 0 for name in LIMITS}})
            area['people'] += lot['residents']
            for name in LIMITS: area[name] += (lot[name] or 0) * lot['residents']
    for area in found.values():
        for name in LIMITS: area[name] = round(area[name] / area['people'])
    return found


def left(lots):
    """Businesses and homes that left or are about to: how many of each kind, why, and where the first few are."""
    groups = {}
    for lot in lots:
        why = lot['state'][9:] if lot['state'].startswith('Abandoned') else 'land value too low, will leave' if lot.get('landValueTooLow') else None
        if why: groups.setdefault((lot['estate'], why), []).append([round(lot['center'][0]), round(lot['center'][2])])
    return [f'{len(places)} x {estate} {why}, at {places[:4]}' for (estate, why), places in sorted(groups.items(), key=lambda item: -len(item[1]))]


def problems(lots, load=1.05, people=100):
    out = []
    for used, name, places, users, workers, jobs, at in services(lots):
        if used > (0.9 if name in ('Police', 'Hospital', 'Elementary', 'HighSchool', 'University') else load): out.append(f'{name} at {at}: {users} users for {places} places ({used:.0%})')
        elif workers < jobs * 0.7: out.append(f'{name} at {at}: only {workers} of {jobs} jobs filled')
    for key, area in sorted(areas(lots).items(), key=lambda item: item[1]['health']):
        weak = [f'{name} {area[name]}' for name, limit in LIMITS.items() if area[name] < limit]
        if weak and area['people'] >= people: out.append(f'Homes near {key}, {area["people"]} people: ' + ', '.join(weak))
    return out


def parking(lots, limit=50, count=8):
    """The buildings shortest of parking (from version 0.9 of the mod). 75 and up is enough; homes lose 0.2 quality of life per point under 100."""
    short = sorted((lot for lot in lots if lot.get('parking') is not None and lot['state'] == 'Built' and lot['residents'] + lot['workers'] and lot['parking'] < limit), key=lambda lot: lot['parking'])
    rows = [f"  {lot['estate'] if lot['service'] == 'None' else lot['service']} at {[round(lot['center'][0]), round(lot['center'][2])]}: parking {lot['parking']:.0f}, {lot['carSpaces']} own spaces, {lot['residents'] + lot['workers']} people" for lot in short[:count]]
    return [f'Short of parking: {len(short)} buildings'] + rows if short else []


def slowed(state, count=8):
    """Streets where parked cars halve the speed: every street with cars parked along it that has no parking strips."""
    roads = [road for road in state['roads'] if road.get('slowedByParking')]
    roads.sort(key=lambda road: road['flowMean'] or 0)
    return [f"Slowed by parked cars: {len(roads)} roads, the slowest " + ', '.join(f"{[round(v) for v in road['mid'][::2]]} ({road['carsParked']} cars, flow {road['flowMean']})" for road in roads[:count])] if roads else []


BUS_LIMIT, BUS_MONTHS = 2, 6  # Highest cost per rider a month, and the months a new line gets to find its riders
BUS_FILE = pathlib.Path(__file__).with_name('bus-lines.json')  # The month each line was first seen


def buses(state):
    """Per bus line: riders, buses and cost per rider, and whether it is old enough to be revised."""
    seen = json.loads(BUS_FILE.read_text(encoding='utf-8')) if BUS_FILE.exists() else {}
    known, rows = seen.setdefault(state['city'], {}), []
    for line in state['transit']['lines']:
        # A month in the future means an older save was loaded: count again from now
        first = min(known.get(str(line['line']), state['month']), state['month'])
        known[str(line['line'])] = first
        months = state['month'] - first
        cost = line['cost'] / line['users'] if line['users'] else float('inf')
        note = '' if cost <= BUS_LIMIT else ', REVISE' if months >= BUS_MONTHS else f', still new: check again in {BUS_MONTHS - months} months'
        rows.append(f"Bus line {line['line']}: {line['users']} riders, {line['buses']} of {line['wanted']} buses, {line['cost']:.0f} a month, {cost:.2f} per rider{note}")
    BUS_FILE.write_text(json.dumps(seen, indent=1), encoding='utf-8')
    if state['transit'].get('whyMissing'): rows.append(f"{state['transit']['busesMissing']} buses missing: {state['transit']['whyMissing']}")
    return rows


def people(state):
    """What everyone with a trip does now, and when those at home and at work leave."""
    now = state.get('people')
    if not now: return []  # Mod before 0.11, or the game hasn't run since the city was loaded
    return ['People: ' + ', '.join(f'{key} {value}' for key, value in now.items() if not isinstance(value, list)),
            f"Leaving in the coming months, from home: {now['leavingHome']}, from work: {now['leavingWork']}"]


if __name__ == '__main__':
    lots = bridge.read('lots.json')['lots']
    if '--all' in sys.argv:
        for row in services(lots): print(f'{row[0]:5.0%}', *row[1:])
        for key, area in sorted(areas(lots).items()): print(key, area)
    else: print('\n'.join(problems(lots) + left(lots)) or 'No problems')
    state = bridge.read('state.json')
    for line in bridge.warnings(state) + bridge.milestones(state): print(line)
    schools = sorted((lot['context'], lot['service'], [round(lot['center'][0]), round(lot['center'][2])]) for lot in lots if lot.get('context') is not None and lot['state'] == 'Built')
    if schools: print(f'Schools with a context below 40: {sum(school[0] < 40 for school in schools)} of {len(schools)}, lowest: ' + ', '.join(f'{name} at {at} {context:.0f}' for context, name, at in schools[:5]))
    print('\n'.join(parking(lots) + slowed(state) + buses(state) + people(state)))
    print('Monthly cost with 10 jobs:', {name: round(monthly(state, name, 10)) for name in COST})
    for name in PLACES:
        rows = [row for row in services(lots) if row[1] == name]
        if rows: print(f'{name}: {sum(row[3] for row in rows)} users, {sum(row[2] for row in rows)} places')
