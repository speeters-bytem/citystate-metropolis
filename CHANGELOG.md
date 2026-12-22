# Changelog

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
