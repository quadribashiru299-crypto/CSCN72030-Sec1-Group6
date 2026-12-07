# Floor plan — AI layout reference

`floorplan-ai-reference.png` is an oblique isometric layout draft generated as a
visual reference for the store floor plan view.

## What it is good for

- Overall room layout and adjacency: chilled cases, walk-in cooler, frozen
  chest, produce islands, service counter, gondola racks, three checkout lanes,
  entrance vestibule, cart bay, storage, office, washroom, staff room, HVAC plant.
- Ceiling layout: ventilation ducts and supply grilles, light grid, smoke point.
- Clean white/flat vector style matching the dashboard palette.

## What it must NOT be used for

The raster's numbered markers are **not authoritative**. AI generation produced
duplicate and misplaced numbers. The real device markers live in
`SmartShop/UI/floorplan.html` / `floorplan.js` and must match this table:

| ID | Device | Zone |
|---|---|---|
| 01 | StoreTemperatureSensor | Sales floor centre |
| 02 | RefrigeratorTemperature | Chilled case |
| 03 | CheckoutSensor | Checkout lane |
| 04 | ShelfStockSensor | Gondola rack |
| 05 | OccupancySensor | Sales floor |
| 06 | ShockSensor | Storage |
| 07 | SmokeDetector | Ceiling near storage |
| 08 | LightingController | Ceiling light zone |
| 09 | VentilationController | HVAC plant |
| 10 | CheckoutStationController | Checkout lane |
| 11 | EntranceLockController | Entrance door |
| 12 | AlarmController | Entrance ceiling |

The SVG marker layer in the HTML is the source of truth for numbering, status
color, labels, and click-to-detail behavior.
