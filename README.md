# CSCN72030-Sec1-Group6

# SmartShop – SCADA/HMI Smart Store Monitoring & Control Solution

**Course:** CSCN72030 – Software Development Life Cycle III (Fall 2026)  
**Section / Group:** Sec 1 – Group 6  
**Repository:** CSCN72030-Sec1-Group6  

---

## 1. Project Overview
SmartShop is a centralized SCADA/HMI store supervisory and control web application built in **C# (ASP.NET MVC)**. It bridges physical store telemetry and facility automation with a lightweight in-store purchase event simulator. 

Store administrators use a unified browser-based HMI dashboard to monitor live telemetry from seven looped ASCII field sensors, evaluate readings against configurable thresholds (Normal, Warning, Critical), inspect SQLite audit and event logs, and dispatch manual supervisory overrides to five facility actuators.

---

## 2. Team Members & Module Responsibility Matrix

| Member | Core Devices & Modules Assigned |
|---|---|
| **Bashiru** | `CheckoutSensor`, `CheckoutStationController`, `KioskPurchaseSimulator` |
| **Farhiya** | `ShockSensor`, `SmokeDetector`, `AlarmController`, RBAC Authentication |
| **Kristyna** | `StoreTemperatureSensor`, `LightingController`, `VentilationController`, Telemetry & Command Schemas |
| **Olawale** | `OccupancySensor`, `EntranceLockController`, MVC HMI Dashboard View |
| **Weiming** | `RefrigeratorTemperature`, `ShelfStockSensor`, Threshold Classification Engine |

---

## 3. System Architecture & Scope

### A. Monitored Sensors (7 Devices – Looped ASCII Streams)
1. **StoreTemperatureSensor:** Ambient indoor thermal and humidity monitoring.
2. **RefrigeratorTemperature:** Perishable cold chain monitoring.
3. **ShelfStockSensor:** Stock inventory tracking.
4. **OccupancySensor:** Optical customer capacity tracker.
5. **CheckoutSensor:** Self-checkout lane activity and paper status.
6. **ShockSensor:** Showcase accelerometer detecting tampering and physical impacts.
7. **SmokeDetector:** Facility fire and safety detection.

### B. Controlled Actuators (5 Devices – HMI Supervisory Override)
1. **LightingController:** Multi-zone retail lighting (On / Off / Dim).
2. **VentilationController (HVAC):** Airflow and climate regulation (Auto / Boost / Off).
3. **EntranceLockController:** Warnings and manual entry gate locking when occupancy is exceeded.
4. **CheckoutStationController:** Supervisory remote enable/disable/lock of self-service lanes.
5. **AlarmController:** Audible siren and strobe alarms for emergency incidents.

### C. Supporting Modules
* **KioskPurchaseSimulator:** Single-click test screen simulating an in-store item purchase without customer registration, cart, or payment workflows. Automatically decrements `ShelfStockSensor` and triggers an event on `CheckoutSensor`.
* **LoggingService:** SQLite database persisting `EventLog` (telemetry alerts) and `AuditTrail` (administrative commands).
* **RBAC Authentication:** Enforces role-based checks for manual actuator override commands.

---

## 4. Milestone Schedule (Project Management Plan)
* **Milestone 1 (M1 – Nov 13, 2026):** Requirements Definition and Detailed Design (T01–T13)
* **Milestone 2 (M2 – Nov 27, 2026):** Integration & Usability Test Plan (T14–T27)
* **Milestone 3 (M3 – Dec 11, 2026):** Test Report & Final Delivery (T28–T34)

---

## 5. Git Hygiene & Development Rules
* **Protected Main Branch:** Direct pushes to `main` are strictly prohibited.
* **Task Branching:** Every feature must be developed on a dedicated branch named `feature/tXX-description`.
* **Code Review:** Every Pull Request into `main` requires passing local automated tests and at least one approving peer review.
* **Ignored Artifacts:** Only `.cs`, `.cshtml`, configuration files, and simulation files are committed. Build output folders (`bin/`, `obj/`, `.vs/`) are strictly ignored.
---

## 6. Repository Folder Structure & Module Responsibilities

The codebase is organized into modular directories reflecting the separation of concerns:

```	text
CSCN72030-Sec1-Group6/
├── .gitignore
├── README.md
├── SmartShop.sln
└── SmartShop/
    ├── Core/             # Base abstract classes (Device, Sensor, Controller)
    ├── Models/           # Shared DTOs (TelemetryPayload, CommandRequest, Enums)
    ├── Devices/          # Concrete implementations of the 7 sensors and 5 actuators
    ├── Storage/          # SQLite database context, schemas, and LoggingService
    ├── UI/               # Presentation layer (Views / Controllers)
    └── Data/             # Looped ASCII simulation telemetry files (.txt)
```

### Directory Descriptions
* **Core**: Contains abstract baseline definitions (`Device`, `Sensor`, `Controller`). No specific store hardware logic belongs here; it defines the common contracts that all devices inherit.
* **Models**: Shared Data Transfer Objects (DTOs) and data schemas (e.g., `TelemetryPayload`, `CommandRequest`, `CommandResult`, and `DeviceStatus` enums). Ensures uniform data exchange across modules without tight coupling.
* **Devices**: Houses individual concrete implementations for all 7 simulated sensors and 5 supervisory actuators assigned across the team members.
* **Storage**: Implements the SQLite database tables (`EventLog`, `AuditTrail`) and the logging engine for persisting alarms and supervisor overrides.
* **UI**: Contains the presentation interface components, including the supervisory HMI dashboard and the purchase event simulator.
* **Data**: Stores the raw, cyclic ASCII simulation text files (e.g., `store_temp.txt`, `fridge_temp.txt`) read by the sensor simulators.

## Run the integrated SmartShop demo

Run the admin page from the repository root with the .NET 10 SDK. In PowerShell 7:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:SmartShop__AdminEmail = 'admin@example.test'
$env:SmartShop__AdminPassword = Read-Host 'Choose a demo password (at least 12 characters)' -MaskInput
dotnet run --project SmartShop.Admin -- --urls http://localhost:5080
```

Open http://localhost:5080 to see seven simulated sensors and five actuators.
Sign in as `admin@example.test` to send commands and view the SQLite logs.
The app stores the initial account once and keeps its password on restart.

1. Watch the smoke detector change. Warnings, critical readings and unavailable sensor readings appear under **Recent sensor events**.
2. Click **Activate Alarm**, then **Deactivate Alarm**. Match the confirmed state and saved ID to **Recent command audit**.
3. Enter `MILK-1L` in the kiosk simulator. The purchase updates shelf stock and saves an event.
4. Restart with the same database file and check that earlier entries are still present.

See [the integration test report](docs/test-report.md) for the verification results.

The database is stored in the current user's local application data folder
under `SmartShop/smartshop.db`. Set `SmartShop__DatabasePath` before running to use
a different database file. Inspect the audit history with:

```sql
SELECT AuditId, AdminUserId, Action, RequestedState, PreviousState,
       ConfirmedState, IsSuccess, ErrorMessage
FROM AuditTrail
ORDER BY AuditId DESC;
```
