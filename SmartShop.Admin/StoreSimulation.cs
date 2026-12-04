using System.Globalization;
using System.Security.Claims;
using Microsoft.Data.Sqlite;
using SmartShop.Core;
using SmartShop.Devices;
using SmartShop.Models;
using SmartShop.Services;

namespace SmartShop.Admin;

public sealed record DeviceTile(
    int Id, string Name, string? Value, string? Unit, string Condition,
    string Quality, DateTime? ObservedAtUtc, bool LastKnown,
    IReadOnlyList<DeviceAction> Actions, string? CommandOutcome = null);

public sealed record DeviceAction(string Value, string Label);

public sealed record DashboardSnapshot(
    DateTimeOffset GeneratedAtUtc,
    IReadOnlyList<DeviceTile> Sensors,
    IReadOnlyList<DeviceTile> Actuators);

public sealed class StoreSimulation(
    AdminDatabase database,
    CommandPipeline commands,
    ILogger<StoreSimulation> logger) : BackgroundService
{
    private sealed record Actuator(Controller Device, string Name, DeviceAction[] Actions);

    private readonly object _gate = new();
    private readonly ShelfStockSensor _shelfStock = new(Data("shelf_stock_sensor.txt"), Data("shelf_items.txt"));
    private readonly CheckoutSensor _checkout = new(Data("checkout_sensor.txt"));
    private readonly (Sensor Device, string Name)[] _otherSensors =
    [
        (new StoreTemperatureSensor(Data("store_temperature_sensor.txt")), "Store temperature"),
        (new RefrigeratorTemperature(Data("refrigerator_temperature.txt")), "Refrigerator temperature"),
        (new OccupancySensor(Data("occupancy_sensor.txt")), "Occupancy"),
        (new ShockSensor(Data("shock_sensor.txt")), "Showcase shock"),
        (new SmokeDetector(Data("smoke_detector.txt")), "Smoke detector")
    ];
    private readonly Actuator[] _actuators =
    [
        new(new LightingController(8, "Lighting", true, 100), "Lighting",
            [new("On", "Turn on"), new("Off", "Turn off"), new("50", "Set brightness to 50%")]),
        new(new VentilationController(9, "Ventilation", "Auto", 40), "Ventilation",
            [new("Auto", "Auto"), new("Boost", "Boost"), new("Off", "Turn off")]),
        new(new EntranceLockController(Data("entrance_lock.txt")), "Entrance lock",
            [new("Locked", "Lock"), new("Unlocked", "Unlock")]),
        new(new CheckoutStationController(Data("checkout_station.txt")), "Checkout station",
            [new("Open", "Open lane"), new("Closed", "Close lane")]),
        new(new AlarmController(Data("alarm_controller.txt")), "Alarm",
            [new("Active", "Activate Alarm"), new("Inactive", "Deactivate Alarm")])
    ];
    private readonly Dictionary<int, DeviceTile> _sensorTiles = [];
    private readonly Dictionary<int, (DeviceStatus Status, bool Available)> _previousReadings = [];
    private readonly Dictionary<int, string> _commandOutcomes = [];

    private static string Data(string name) => Path.Combine(AppContext.BaseDirectory, "Data", name);

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        PollDevices();
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            PollDevices();
        }
    }

    private void PollDevices()
    {
        lock (_gate)
        {
            foreach (var (sensor, name) in _otherSensors)
            {
                PollSensor(sensor, name);
            }

            PollSensor(_shelfStock, "Shelf stock");
            PollSensor(_checkout, "Checkout activity");
            foreach (var actuator in _actuators)
            {
                actuator.Device.ReadData();
            }
        }
    }

    public DashboardSnapshot Snapshot()
    {
        lock (_gate)
        {
            return new DashboardSnapshot(DateTimeOffset.UtcNow,
                _sensorTiles.Values.OrderBy(tile => tile.Id).ToArray(),
                _actuators.Select(ActuatorTile).ToArray());
        }
    }

    public (bool Authorized, CommandResult Result, long? AuditId)? ExecuteCommand(
        ClaimsPrincipal principal, int deviceId, string requestedState)
    {
        lock (_gate)
        {
            var actuator = Array.Find(_actuators, entry => entry.Device.DeviceId == deviceId);
            if (actuator is null)
            {
                return null;
            }

            var response = commands.Execute(principal, actuator.Device, requestedState);
            if (response.Authorized)
            {
                _commandOutcomes[deviceId] = response.Result.IsSuccess ? "Confirmed" : "Rejected";
            }

            return response;
        }
    }

    public string SimulatePurchase(string? itemId)
    {
        lock (_gate)
        {
            var kiosk = new KioskPurchaseSimulator(_checkout, _shelfStock);
            var result = kiosk.SimulatePurchase(itemId ?? string.Empty);
            if (!result.IsSuccess || result.CheckoutTelemetry is not { } telemetry)
            {
                return result.Message;
            }

            _sensorTiles[_checkout.DeviceId] = SensorTile(_checkout, "Checkout activity", telemetry);
            var stockTelemetry = _shelfStock.GetTelemetry();
            _sensorTiles[_shelfStock.DeviceId] = SensorTile(_shelfStock, "Shelf stock", stockTelemetry);
            try
            {
                long eventId = database.SaveEvent(telemetry, result.Message);
                return $"Simulated purchase completed. Saved sensor event #{eventId}.";
            }
            catch (SqliteException exception)
            {
                logger.LogError(exception, "SQLite could not record a completed simulated purchase.");
                return "The simulated purchase changed the stock, but SQLite could not save the event.";
            }
        }
    }

    private void PollSensor(Sensor sensor, string name)
    {
        // These concrete sensors expose cached telemetry. The others advance their files in GetTelemetry.
        if (sensor is OccupancySensor or CheckoutSensor or SimulatedLevelSensor)
        {
            sensor.ReadData();
        }

        var reading = sensor.GetTelemetry();
        _sensorTiles[sensor.DeviceId] = SensorTile(sensor, name, reading);

        var condition = (reading.Status, reading.IsDataAvailable);
        if (_previousReadings.TryGetValue(sensor.DeviceId, out var previous) && previous == condition)
        {
            return;
        }

        try
        {
            if (!reading.IsDataAvailable)
            {
                database.SaveEvent(reading, $"{name} reading unavailable.");
            }
            else if (reading.Status != DeviceStatus.Normal)
            {
                database.SaveEvent(reading, $"{name} reported {reading.Status}.");
            }

            _previousReadings[sensor.DeviceId] = condition;
        }
        catch (SqliteException exception)
        {
            logger.LogError(exception, "SQLite could not record an event for {Sensor}.", name);
        }
    }

    private static DeviceTile SensorTile(Sensor sensor, string name, TelemetryPayload reading) =>
        new(sensor.DeviceId, name, reading.Value?.ToString("0.##", CultureInfo.InvariantCulture),
            reading.Unit, reading.IsDataAvailable ? reading.Status.ToString() : "Unknown",
            reading.IsDataAvailable ? "Available" : "Unavailable",
            sensor.LastUpdated == default ? null : sensor.LastUpdated,
            !reading.IsDataAvailable && reading.Value.HasValue, []);

    private DeviceTile ActuatorTile(Actuator actuator)
    {
        var device = actuator.Device;
        var config = device.GetConfig();
        string? value = config.State;
        if (value is not null && value != "Off" && config.Value.HasValue)
        {
            value = $"{value} · {config.Value.Value}%";
        }

        return new DeviceTile(device.DeviceId, actuator.Name, value, null, "N/A",
            device.IsDataAvailable ? "Available" : "Unavailable",
            device.LastUpdated == default ? null : device.LastUpdated,
            !device.IsDataAvailable && device.LastUpdated != default,
            actuator.Actions, _commandOutcomes.GetValueOrDefault(device.DeviceId));
    }
}
