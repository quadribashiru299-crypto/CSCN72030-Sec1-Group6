using SmartShop.Core;
using SmartShop.Devices;
using SmartShop.Models;
using SmartShop.Storage;

namespace SmartShop.Web;

/// <summary>
/// Builds the in-memory device registry used by the Minimal API host and HMI.
/// All telemetry reads and actuator commands flow through this hub instead of
/// leaving mock state in the browser.
/// </summary>
public sealed class DeviceHub
{
    private readonly List<Device> _devices;
    private readonly Logger? _logger;
    private readonly Dictionary<int, (DeviceStatus Status, bool Available)> _lastSeen = new();

    /// <summary>
    /// Administrator IDs allowed to command devices. The login screen is still a
    /// front-end mock, so this is checked on the server instead of trusting any
    /// non-empty ID the browser sends.
    /// </summary>
    public static readonly IReadOnlySet<string> AdminIds = new HashSet<string> { "admin-01" };

    public static bool IsAdmin(string? adminUserId) =>
        adminUserId is not null && AdminIds.Contains(adminUserId.Trim());

    /// <summary>Recent events shown in the dashboard's Event log.</summary>
    public EventFeed Events { get; } = new();

    public DeviceHub(string dataDirectory, Logger? logger = null)
    {
        _logger = logger;
        string Data(string fileName) => Path.Combine(dataDirectory, fileName);

        _devices = new List<Device>
        {
            new StoreTemperatureSensor(Data("store_temperature_sensor.txt")),
            new RefrigeratorTemperature(Data("refrigerator_temperature.txt")),
            new CheckoutSensor(Data("checkout_sensor.txt")),
            new ShelfStockSensor(
                Data("shelf_stock_sensor.txt"),
                Data("shelf_items.txt")),
            new OccupancySensor(Data("occupancy_sensor.txt")),
            new ShockSensor(Data("shock_sensor.txt")),
            new SmokeDetector(Data("smoke_detector.txt")),
            new LightingController(8, "LightingController", isOn: true, brightnessPercent: 80),
            new VentilationController(9, "VentilationController", "Auto", fanSpeedPercent: 62),
            new CheckoutStationController(Data("checkout_station.txt"), deviceId: 10),
            new EntranceLockController(),
            new AlarmController()
        };
    }

    public IReadOnlyList<Device> Devices => _devices;

    public Device? Find(int deviceId) =>
        _devices.FirstOrDefault(device => device.DeviceId == deviceId);

    public string Mode { get; private set; } = "Manual";

    private T Get<T>() where T : Device => _devices.OfType<T>().Single();

    public void SetMode(string mode)
    {
        if (Mode == mode) return;
        bool automatic = mode == "Automatic";
        Get<EntranceLockController>().SetAutomaticMode(automatic);
        Get<AlarmController>().SetAutomaticMode(automatic);
        if (automatic)
        {
            var fan = Get<VentilationController>();
            fan.SetConfig(new CommandRequest(fan.DeviceId, "Auto", "admin-01"));
        }
        Mode = mode;
        Events.Add("system", "info", null, $"{mode} mode on",
            automatic ? "System · lock, alarm and ventilation follow the sensors" : "System · administrator controls the devices");
    }

    public void Refresh()
    {
        foreach (Device device in _devices)
        {
            // Temperature advances inside GetTelemetry. Lock and alarm follow sensors.
            if (device is StoreTemperatureSensor or EntranceLockController or AlarmController)
                continue;
            device.ReadData();
        }

        var temperature = Get<StoreTemperatureSensor>();
        var reading = temperature.GetTelemetry();
        if (Mode != "Automatic") return;

        Get<EntranceLockController>().ApplyOccupancy(Get<OccupancySensor>().GetTelemetry());
        Get<AlarmController>().ApplySmoke(Get<SmokeDetector>().GetTelemetry());
        Get<VentilationController>().ApplyTemperature(reading, temperature.Thresholds);
    }

    /// <summary>
    /// Logs every sensor whose status or availability changed since the last
    /// sample. Called after each Refresh, so a steady reading is logged once.
    /// </summary>
    public void RecordChanges()
    {
        foreach (Sensor sensor in _devices.OfType<Sensor>())
        {
            var now = (sensor.Status, sensor.IsDataAvailable);
            bool first = !_lastSeen.TryGetValue(sensor.DeviceId, out var before);
            _lastSeen[sensor.DeviceId] = now;
            if (first && now.Status == DeviceStatus.Normal && now.IsDataAvailable) continue;
            if (!first && before == now) continue;

            string reading = sensor.Value is double v ? $"{v:0.##} {sensor.Unit}" : "no reading";
            string id = $"ID {sensor.DeviceId:00}";
            if (!now.IsDataAvailable)
                Events.Add("alert", "warn", sensor.DeviceId, $"{sensor.DeviceName} unavailable", $"Data lost · {id}");
            else if (now.Status == DeviceStatus.Normal)
                Events.Add("system", "info", sensor.DeviceId, $"{sensor.DeviceName} back to normal", $"Normal · {id} · {reading}");
            else
                Events.Add("alert", now.Status == DeviceStatus.Critical ? "crit" : "warn", sensor.DeviceId,
                    $"{sensor.DeviceName} {now.Status.ToString().ToLowerInvariant()}", $"{now.Status} · {id} · {reading}");

            Save(() => _logger?.SaveEvent(sensor.GetTelemetry(), $"Status changed to {now.Status}"));
        }
    }

    // Logging must never stop the dashboard: a database problem is reported, not thrown.
    private void Save(Action write)
    {
        try { write(); }
        catch (Exception ex) { Events.Add("system", "warn", null, "Could not save to database", $"System · {ex.Message}"); }
    }

    public IReadOnlyList<object> Snapshot() =>
        _devices.OrderBy(device => device.DeviceId).Select(ToDto).ToList();

    public object? FindSnapshot(int deviceId) =>
        _devices.FirstOrDefault(device => device.DeviceId == deviceId) is { } device
            ? ToDto(device)
            : null;

    public CommandResult SendCommand(int deviceId, string requestedState, string adminUserId)
    {
        if (Find(deviceId) is not Controller controller)
        {
            return new CommandResult(false, string.Empty, "Selected device is not a controllable actuator.");
        }

        // The schema records signed-out attempts as 'Unauthenticated'.
        if (string.IsNullOrWhiteSpace(adminUserId)) adminUserId = "Unauthenticated";
        var request = new CommandRequest(deviceId, requestedState, adminUserId);
        string previous = controller.CurrentConfig.State;
        long? auditId = null;
        Save(() => auditId = _logger?.StartAudit(request, previous));

        // Match the dashboard's locked devices. HVAC retains its own override.
        CommandResult result =
            !IsAdmin(adminUserId) ? new CommandResult(false, previous, "Administrator sign-in required.")
            : Mode == "Automatic" && deviceId is (8 or 11 or 12) ? new CommandResult(false, previous, "Switch to Manual first.")
            : controller.SetConfig(request);

        if (auditId is long id) Save(() => _logger!.FinishAudit(id, result));

        string who = adminUserId;
        if (result.IsSuccess)
            Events.Add("command", "cmd", deviceId, $"{controller.DeviceName} set to {result.ConfirmedState}",
                $"{who} · ID {deviceId:00} · {previous} → {result.ConfirmedState} · Confirmed");
        else
            Events.Add("command", "reject", deviceId, $"{controller.DeviceName} change rejected",
                $"{who} · ID {deviceId:00} · {previous} → {requestedState} · {result.ErrorMessage}");
        return result;
    }

    /// <summary>
    /// Hands the checkout lane back to its simulation file after an admin
    /// override. Same admin check and logging as a command.
    /// </summary>
    public CommandResult ResumeCheckout(string adminUserId)
    {
        var station = Get<CheckoutStationController>();
        if (string.IsNullOrWhiteSpace(adminUserId)) adminUserId = "Unauthenticated";
        string previous = station.CurrentConfig.State;
        var request = new CommandRequest(station.DeviceId, "Resume simulation", adminUserId);
        long? auditId = null;
        Save(() => auditId = _logger?.StartAudit(request, previous));

        CommandResult result;
        if (!IsAdmin(adminUserId))
        {
            result = new CommandResult(false, previous, "Administrator sign-in required.");
        }
        else
        {
            station.ResumeSimulation();
            station.ReadData();
            result = new CommandResult(true, station.CurrentConfig.State);
        }

        if (auditId is long id) Save(() => _logger!.FinishAudit(id, result));
        string who = adminUserId;
        Events.Add("command", result.IsSuccess ? "cmd" : "reject", station.DeviceId,
            result.IsSuccess ? $"{station.DeviceName} following simulation again" : $"{station.DeviceName} resume rejected",
            $"{who} · ID {station.DeviceId:00} · {(result.IsSuccess ? $"now {result.ConfirmedState}" : result.ErrorMessage)}");
        return result;
    }

    public KioskPurchaseResult Purchase(string itemId, int stationId)
    {
        var shelf = _devices.OfType<ShelfStockSensor>().First();
        var checkout = _devices.OfType<CheckoutSensor>().First();

        if (!shelf.TryRemoveStock(itemId, 1, out string? errorMessage))
        {
            return new KioskPurchaseResult(false, errorMessage ?? "Purchase was rejected.");
        }

        TelemetryPayload checkoutTelemetry = checkout.RecordTransaction();
        Events.Add("system", "info", checkout.DeviceId, $"Kiosk purchase: {itemId}", $"Kiosk · station {stationId} · 1 unit");
        var purchaseEvent = new PurchaseEvent(itemId, -1, stationId);
        return new KioskPurchaseResult(true, $"Purchased 1 unit of {itemId}.", purchaseEvent, checkoutTelemetry);
    }

    public object Inventory() =>
        _devices.OfType<ShelfStockSensor>().First().GetInventory();

    /// <summary>Per-item shelf levels that need an administrator restock decision.</summary>
    public IReadOnlyList<RestockAlert> RestockAlerts() =>
        _devices.OfType<ShelfStockSensor>()
            .First()
            .GetRestockAlerts()
            .Where(alert => alert.Level is RestockAlert.LevelWarning or RestockAlert.LevelCritical)
            .ToList();

    private static object ToDto(Device device)
    {
        Controller? controller = device as Controller;
        Sensor? sensor = device as Sensor;
        TelemetryPayload? controllerTelemetry = controller?.GetTelemetry();
        double? value = sensor is not null
            ? sensor.Value
            : controllerTelemetry?.Value;
        string unit = sensor is not null ? sensor.Unit : controllerTelemetry?.Unit ?? "bool";

        return new
        {
            id = device.DeviceId,
            name = device.DeviceName,
            className = device.GetType().Name,
            kind = controller is null ? "sensor" : "actuator",
            value,
            unit,
            status = (int)device.Status,
            statusLabel = device.Status.ToString(),
            available = device.IsDataAvailable,
            timestamp = device.LastUpdated,
            state = controller?.CurrentConfig.State,
            manualOverride = (device as CheckoutStationController)?.IsManualOverride,
            config = controller is null
                ? null
                : new { state = controller.CurrentConfig.State, value = controller.CurrentConfig.Value }
        };
    }
}

