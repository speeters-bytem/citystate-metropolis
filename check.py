"""Check every service building and every neighbourhood, not only the city averages.

python check.py            all problems
python check.py --all      every service building and neighbourhood
A service gives full quality up to its capacity and none at twice its capacity (the game shows it in red then).
Capacity is estimated as workers x places per worker; the layout of a building can lower it a little."""
import sys
import bridge

PLACES = {'Elementary': 10, 'HighSchool': 12, 'University': 4, 'Hospital': 0.5, 'Police': 300}
# Monthly cost per worker before the wage index, and the group in state.json that pays it
COST = {'Elementary': (10, 'EDU'), 'HighSchool': (18, 'EDU'), 'University': (40, 'EDU'), 'Hospital': (60, 'HOS'), 'Police': (40, 'POL'),
        'Gas': (100, 'POW'), 'Pump': (100, 'WAT'), 'Landfill': (15, 'WAS')}
WORKERS_PER_BLOCK = {'Elementary': 2, 'HighSchool': 2, 'University': 1, 'Hospital': 2, 'Police': 2, 'Gas': 1, 'Pump': 1, 'Landfill': 0.5}
HOMES = ('LC', 'MC', 'UC')
LIMITS = {'health': 60, 'education': 45, 'security': 60, 'airQuality': 60, 'environment': 45, 'qualityOfLife': 60, 'landValue': 35}


def wage_index(state):
    group = next(row for row in state['estates'] if row['type'] == 'HOS')
    return group['expenses'] / group['population'] / COST['Hospital'][0] if group['population'] else 1


def monthly(state, service, workers):
    """What a service with this many workers will cost every month. Ask this before building it."""
    return workers * COST[service][0] * wage_index(state)


def services(lots):
    rows = []
    for lot in lots:
        if lot['service'] in PLACES and lot['state'] == 'Built':
            places = lot['workers'] * PLACES[lot['service']]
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
    else: print('\n'.join(problems(lots)) or 'No problems')
    state = bridge.read('state.json')
    print('Monthly cost per worker:', {name: round(monthly(state, name, 1)) for name in COST})
    for name in PLACES:
        rows = [row for row in services(lots) if row[1] == name]
        if rows: print(f'{name}: {sum(row[3] for row in rows)} users, {sum(row[2] for row in rows)} places')
