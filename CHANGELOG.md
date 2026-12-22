# Changelog

## 0.5 (2026-12-22)

- Game speed: `set_speed` pauses the game or sets its speed.
- Money: `move_fund` moves money in and out of the sovereign fund, and `repay_loan` repays the loan. **Deposits and `repay_loan` are not tested in the game yet.**
- The mod pauses the game at the start of a month when the city loses money and the cash lasts less than three months. The option "Pause when the money runs out" turns this off. **Not tested in the game yet.**
- `state.json`: `speed`, `alarm`, `budget.fund` and `budget.roadsUpkeep`.
- `check.py` lists service buildings that are too full or short of staff, and neighbourhoods with low scores.
- Best practices: lessons on bus lines, the monthly cost of services, and parks.

## 0.4 (2026-12-22)

- Buses: `rethink_trips` asks people who are at home to choose between car and bus again, and counts why others don't take the bus.
- Parks: `add_props` and `remove_props` for trees, benches and other props. **`remove_props` is not tested in the game yet.**
- `state.json`: `propTypes` and `parksUpkeep`. `lots.json`: `nature` and `environment` per lot.
- Best practices: lessons on traffic lights, bus lines, landfills and parks.

## 0.3 (2026-12-22)

- Bus lines: `add_bus_line`, `remove_bus_line`, and `transit` in `state.json`.
- Junctions: `set_signals`, `set_lanes`, `inspect_junction`, and `signals` per junction in `state.json`.
- First version published on GitHub.

## 0.2 (2026-12-22)

- `set_tax`.
- `quote` and `maxCost` for `zone` and `zone_row`.

## 0.1 (2026-12-22)

- Export of the city to `state.json` and `lots.json`.
- Roads: `add_road`, `remove_road`, `move_junction`, `set_road_curve`, and `probe` for terrain heights.
- Zoning: `zone`, `zone_row`, `remove_lot`.
- Loan guard: anything that costs more than the balance is refused unless the command allows a loan.
