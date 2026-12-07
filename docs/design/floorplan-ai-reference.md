# Floor plan — AI layout reference

`SmartShop/UI/floorplan-ref.png` is the cleaned oblique isometric base image
embedded in the floor plan view. AI marker circles and stray digits were
removed; the layout and room labels remain.

## What the base image provides

- Overall room layout and adjacency: chilled cases, walk-in cooler, frozen
  chest, produce islands, service counter, gondola racks, three checkout lanes,
  entrance vestibule, cart bay, storage, office, washroom, staff room, HVAC plant.
- Ceiling layout: ventilation ducts and supply grilles, light grid, smoke point.
- Clean white/flat vector style matching the dashboard palette.

## What the base image does NOT provide

The base image contains **no device markers**. All numbered markers are the
SVG overlay in `SmartShop/UI/floorplan.html` (driven by `floorplan.js`) and must
match this table:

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
