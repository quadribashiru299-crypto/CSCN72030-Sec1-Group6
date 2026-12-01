# ASCII Simulation File Format

Specification for the plain-text data files that drive the simulated SmartShop
devices. Every simulated sensor or controller reads its own file, one record per
poll, and loops forever (T03).

## File location and naming

- One file per simulated device, stored under `SmartShop/Data/`.
- File name is descriptive, not authoritative: e.g. `occupancy_sensor.txt`,
  `entrance_lock.txt`. The binding to a device is made by the `device` field inside
  the records, not by the file name.
- Files are copied to the build output, so readers can resolve them relative to the
  application directory: `<None Update="Data\**\*.txt" CopyToOutputDirectory="PreserveNewest" />`
  in `SmartShop/SmartShop.csproj`.

## Line format

```
# a comment line, ignored
8
14
```

Each record is **one number**: the reading. There are no other fields.

- The value is parsed as a `double` with the invariant culture (`.` decimal
  separator) and must be finite.
- On/off devices use `1` and `0`.
- The device is identified by which class reads the file (one file per device),
  and the unit comes from that class (e.g. `OccupancySensor` reports `count`).
- Records carry no timestamp: the file is a loop, so a replayed record is treated
  as fresh and the reader stamps `LastUpdated` with the current UTC time when it
  successfully consumes the record.

A line that is not a single number is rejected. That includes the old
`device|value|unit` layout, so a file left in the old format shows as
unavailable instead of being read silently.

The only exception is `shelf_items.txt`, which is not a reading stream but
ShelfStockSensor's starting inventory: one `itemId|quantity` per line.

## Parsing rules

1. The file is read line by line. Empty lines and lines whose first non-space
   character is `#` are skipped.
2. The rest of the line, trimmed, must parse as a number
   (`SimulationRecord.TryParseValue`). Otherwise the record is rejected and the
   device keeps its last known value.
3. Each device then applies its own value rule (see Device-specific conventions).

## Loop semantics

The file is a closed loop, not a finite log (REQ-TEL-001):

- Each read consumes exactly one record and advances a cursor by one position.
- When the cursor passes the last record it wraps to the first record.
- Therefore a device polled indefinitely keeps producing readings without
  reaching an end, and no EOF state is ever surfaced to the caller.
- The cursor is per-device instance state; two instances of the same device each
  walk the file independently.

## Error handling

A malformed or missing file must never crash the application
(REQ-NFR-REL-001). Behaviour:

| Situation | Result |
|-----------|--------|
| File missing, unreadable, or access denied | `IsDataAvailable = false`, status `Warning`, last known value retained, reason recorded, no exception thrown |
| File present but contains no usable record for this device | Same as above |
| Current record is not a single valid number | That record is rejected, `IsDataAvailable = false`, last known value retained |
| File becomes readable later | The reader retries on the next poll and resumes normally |

`IsDataAvailable = false` is the signal to the HMI that the displayed value is
stale; the payload still carries the previous value so the UI can grey it out
instead of blanking the tile.

## Device-specific conventions

| Device | Unit (from the class) | Value rule | Status mapping |
|--------|---------------|------------|----------------|
| `OccupancySensor` | `count` | finite, non-negative, whole number | threshold bands: `HighWarning`, `HighCritical` |
| `EntranceLockController` | `bool` | `1` = `Locked`, `0` = `Unlocked`, anything else invalid | `Normal` when a state is confirmed |
| `CheckoutSensor` | `count` | finite, whole number, `0`–`100` | threshold bands: `HighWarning` (6), `HighCritical` (9) |
| `CheckoutStationController` | `bool` | `1` = `Open`, `0` = `Closed`, anything else invalid | `Normal` when a state is confirmed; admin override ignores the file until resumed |
| Threshold sensors (`RefrigeratorTemperature`, `ShelfStockSensor`, …) | set in the constructor, e.g. `C` / `count` | finite; range validated by the device's `Validate()` | `LowCritical` / `LowWarning` / `HighWarning` / `HighCritical`, both bands inclusive |

## Example file

```
# SmartShop OccupancySensor looped simulation data
# Format: one reading per line (a single number)
8
14
15
18
20
```

Polling this file four times yields `8` (`Normal`), `14` (`Normal`), `15`
(`Warning`) and `18` (`Warning`); a fifth poll wraps back to `8`.

## Where it is implemented

| Rule | Location |
|------|----------|
| Skip comments, parse the value | `SmartShop/Core/SimulationRecord.cs` → `TryParseValue` (used by `Sensor`, `LoopedDeviceFile` and the checkout / occupancy / entrance-lock readers) |
| Cursor advance and wrap-around | `SmartShop/Core/Sensor.cs` → `NextSimulationRecord` |
| Read on demand from `GetTelemetry()` | `SmartShop/Core/Sensor.cs` → `GetTelemetry` |
| Threshold band evaluation | `SmartShop/Services/ThresholdEngine.cs`, `Sensor.ClassifyStatus` |
| Invalid input handling | `Sensor.MarkUnavailable`, `LastSimulationError` |
