using SmartShop.Core;
using SmartShop.Devices;
using SmartShop.Models;
using SmartShop.Services;

namespace SmartShop.Web;

/// <summary>
/// Builds the in-memory device registry used by the Minimal API host and HMI.
/// All telemetry reads and actuator commands flow through this hub instead of
/// leaving mock state in the browser.
/// </summary>
public sealed partial class DeviceHub
{
    private readonly List<Device> _devices;
    private readonly Dictionary<int, (DeviceStatus Status, bool Available)> _lastSeen = new();

    /// <summary>
    /// Recent events for the dashboard's Event log (memory only). The SQLite
    /// history is written by DeviceHub.Logging.cs.
    /// </summary>
    public EventFeed Events { get; } = new();

    /// <summary>
    /// Administrator IDs allowed to command devices. The login screen is still
    /// front-end only (T23), so the server checks the ID instead of accepting
    /// any non-empty string.
    /// </summary>
    public static readonly IReadOnlySet<string> AdminIds = new HashSet<string> { "admin-01" };

    public static bool IsAdmin(string? adminUserId) =>
        adminUserId is not null && AdminIds.Contains(adminUserId.Trim());

    public DeviceHub(string dataDirectory)
    {
        string Data(string fileName) => Path.Combine(dataDirectory, fileName);

        _devices = new List<Device>
        {
            new StoreTemperatureSensor(Data("store_temperature_sensor.txt")),
            new RefrigeratorTemperature(Data("refrigerator_temperature.txt")),
            new CheckoutSensor(Data("checkout_sensor.txt")),
            new ShelfStockSensor(Data("shelf_items.txt")),
            new OccupancySensor(Data("occupancy_sensor.txt")),
            new ShockSensor(Data("shock_sensor.txt")),
            new SmokeDetector(Data("smoke_detector.txt")),
            new LightingController(8, "LightingController", isOn: true, brightnessPercent: 80),
            new VentilationController(9, "VentilationController", "Auto", fanSpeedPercent: 62),
            new CheckoutStationController(Data("checkout_station.txt"), deviceId: 10),
            new EntranceLockController(),
            new AlarmController()
        };

        StartLogging();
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
                { continue; }
            device.ReadData();
        }

        var temperature = Get<StoreTemperatureSensor>();
        var reading = temperature.GetTelemetry();
        if (Mode == "Automatic")
        {
            Get<EntranceLockController>().ApplyOccupancy(Get<OccupancySensor>().GetCurrentTelemetry());
            Get<AlarmController>().ApplySmoke(Get<SmokeDetector>().GetCurrentTelemetry());
            Get<VentilationController>().ApplyTemperature(reading, temperature.Thresholds);
        }

        _devices.ForEach(Publish);
    }

    /// <summary>
    /// Adds a dashboard event for every sensor whose status or availability
    /// changed since the last sample, so a steady reading appears once.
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
        }
    }

    public IReadOnlyList<object> Snapshot() =>
        _devices.OrderBy(device => device.DeviceId).Select(ToDto).ToList();

    public object? FindSnapshot(int deviceId) =>
        _devices.FirstOrDefault(device => device.DeviceId == deviceId) is { } device
            ? ToDto(device)
            : null;

    public CommandResult SendCommand(int deviceId, string requestedState, string adminUserId)
    {
        // The schema records signed-out attempts as 'Unauthenticated'.
        if (string.IsNullOrWhiteSpace(adminUserId)) adminUserId = "Unauthenticated";
        var request = new CommandRequest(deviceId, requestedState, adminUserId);
        var target = Find(deviceId) as Controller;
        string? previous = target?.CurrentConfig.State;
        long? auditId = null;
        TryLog(() => auditId = _logger?.StartAudit(request, target?.CurrentConfig.State));

        CommandResult result = Execute(request);

        if (auditId is long id) TryLog(() => _logger!.FinishAudit(id, result));
        if (result.IsSuccess && target is not null) Publish(target);
        AddCommandEvent(request, target, previous, result);
        return result;
    }

    private void AddCommandEvent(CommandRequest request, Controller? target, string? previous, CommandResult result)
    {
        if (target is null) return;
        string who = string.IsNullOrWhiteSpace(request.AdminUserId) ? "Unauthenticated" : request.AdminUserId;
        string id = $"ID {request.DeviceId:00}";
        if (result.IsSuccess)
            Events.Add("command", "cmd", request.DeviceId, $"{target.DeviceName} set to {result.ConfirmedState}",
                $"{who} · {id} · {previous} → {result.ConfirmedState} · Confirmed");
        else
            Events.Add("command", "reject", request.DeviceId, $"{target.DeviceName} change rejected",
                $"{who} · {id} · {previous} → {request.RequestedState} · {result.ErrorMessage}");
    }

    private CommandResult Execute(CommandRequest request)
    {
        int deviceId = request.DeviceId;
        if (Find(deviceId) is not Controller controller)
        {
            return new CommandResult(false, string.Empty, "Selected device is not a controllable actuator.");
        }

        if (!IsAdmin(request.AdminUserId))
            return new CommandResult(false, controller.CurrentConfig.State, "Administrator sign-in required.");

        // Match the dashboard's locked devices. HVAC retains its own override.
        if (Mode == "Automatic" && deviceId is (8 or 11 or 12))
            return new CommandResult(false, controller.CurrentConfig.State, "Switch to Manual first.");

        return controller.SetConfig(request);
    }

    /// <summary>
    /// Hands the checkout lane back to its simulation file after an admin
    /// override. Same admin check, audit (DeviceHub.Logging.cs) and Event log
    /// entry as a command.
    /// </summary>
    public CommandResult ResumeCheckout(string adminUserId)
    {
        if (string.IsNullOrWhiteSpace(adminUserId)) adminUserId = "Unauthenticated";
        var station = Get<CheckoutStationController>();
        string previous = station.CurrentConfig.State;
        var request = new CommandRequest(station.DeviceId, "Resume simulation", adminUserId);
        long? auditId = null;
        TryLog(() => auditId = _logger?.StartAudit(request, previous));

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
            Publish(station);
        }

        if (auditId is long id) TryLog(() => _logger!.FinishAudit(id, result));
        Events.Add("command", result.IsSuccess ? "cmd" : "reject", station.DeviceId,
            result.IsSuccess ? $"{station.DeviceName} following simulation again" : $"{station.DeviceName} resume rejected",
            $"{adminUserId} · ID {station.DeviceId:00} · {(result.IsSuccess ? $"now {result.ConfirmedState}" : result.ErrorMessage)}");
        return result;
    }

    public KioskPurchaseResult Purchase(string itemId, int stationId)
    {
        var checkout = Get<CheckoutSensor>();
        var kiosk = new KioskPurchaseSimulator(checkout, Get<ShelfStockSensor>(), stationId);

        CommandResult result = kiosk.SimulatePurchase(itemId, 1, _bus);
        if (!result.IsSuccess)
        {
            return new KioskPurchaseResult(false, result.ErrorMessage ?? "Purchase was rejected.");
        }

        var purchaseEvent = new PurchaseEvent(itemId, -1, stationId);
        Events.Add("system", "info", checkout.DeviceId, $"Kiosk purchase: {itemId}", $"Kiosk · station {stationId} · 1 unit");
        return new KioskPurchaseResult(true, $"Purchased 1 unit of {itemId}.", purchaseEvent, checkout.GetTelemetry());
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

