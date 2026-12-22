"""Before a street loses its trees: which lots along it would have too little land value?

python street.py X Z [X Z ...]     points on the roads
"""
import sys

import bridge

DROP = 15  # Land value a lot can lose with the trees


def margins(lots, road):
    """Per lot along the road: how far its land value is above the point where it leaves (10 below what it needs)."""
    rows = [(round(lot['landValue'] - lot['landValueNeeded'] + 10, 1), lot) for lot in lots if lot['road'] == road and lot.get('landValueNeeded') is not None and lot['residents'] + lot['workers']]
    return sorted(rows, key=lambda row: row[0])


if __name__ == '__main__':
    lots, state = bridge.read('lots.json')['lots'], bridge.read('state.json')
    points = [float(value) for value in sys.argv[1:]]
    for x, z in zip(points[::2], points[1::2]):
        road = min(state['roads'], key=lambda r: (r['mid'][0] - x) ** 2 + (r['mid'][2] - z) ** 2)
        rows = margins(lots, road['index'])
        risk = [row for row in rows if row[0] < DROP]
        print(f"Road {road['index']} at {road['mid'][::2]}, style {road['style']}: {len(rows)} lots, {len(risk)} within {DROP} of leaving")
        for margin, lot in risk: print(f"  {lot['estate']} at {lot['center'][::2]}: land value {lot['landValue']}, needs {lot['landValueNeeded']}, margin {margin}, {lot['residents'] + lot['workers']} people")
