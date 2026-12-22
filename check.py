"""Check every service building and every neighbourhood, not only the city averages.

python check.py            all problems
python check.py --all      every service building and neighbourhood
A service gives full quality up to its capacity and none at twice its capacity (the game shows it in red then).
Capacity comes from the game (version 0.6 of the mod), or is estimated as workers x places per worker."""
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


def problems(lots, load=1.2, people=100):
    out = []
    for used, name, places, users, workers, jobs, at in services(lots):
        if used > load: out.append(f'{name} at {at}: {users} users for {places} places ({used:.0%})')
        elif workers < jobs * 0.7: out.append(f'{name} at {at}: only {workers} of {jobs} jobs filled')
    for key, area in sorted(areas(lots).items(), key=lambda item: item[1]['health']):
        weak = [f'{name} {area[name]}' for name, limit in LIMITS.items() if area[name] < limit]
        if weak and area['people'] >= people: out.append(f'Homes near {key}, {area["people"]} people: ' + ', '.join(weak))
    return out


if __name__ == '__main__':
    lots = bridge.read('lots.json')['lots']
    if '--all' in sys.argv:
        for row in services(lots): print(f'{row[0]:5.0%}', *row[1:])
        for key, area in sorted(areas(lots).items()): print(key, area)
    else: print('\n'.join(problems(lots) + left(lots)) or 'No problems')
    state = bridge.read('state.json')
    print('Monthly cost with 10 jobs:', {name: round(monthly(state, name, 10)) for name in COST})
    for name in PLACES:
        rows = [row for row in services(lots) if row[1] == name]
        if rows: print(f'{name}: {sum(row[3] for row in rows)} users, {sum(row[2] for row in rows)} places')
