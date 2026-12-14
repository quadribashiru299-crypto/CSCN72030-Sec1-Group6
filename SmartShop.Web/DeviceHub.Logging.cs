using SmartShop.Core;
using SmartShop.Devices;
using SmartShop.Models;
using SmartShop.Storage;

namespace SmartShop.Web;

/// <summary>Connects the hub to the MessageBus and the SQLite Logger.</summary>
public sealed partial class DeviceHub
{
    private readonly MessageBus _bus = new();
    private readonly Dictionary<int, (DeviceStatus Status, bool Available)> _lastLogged = new();
    private Logger? _logger;

    private void StartLogging()
    {
        string database = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SmartShopGroup6", "smartshop.db");

        TryLog(() => _logger = new Logger(database));
        _bus.Subscribe(LogStatusChange, "EventLog");
    }

    // EventLog gets a row only when a device changes status or availability.
    private void LogStatusChange(TelemetryPayload reading)
    {
        var current = (reading.Status, reading.IsDataAvailable);
        var previous = _lastLogged.GetValueOrDefault(reading.DeviceId, (DeviceStatus.Normal, true));
        if (current == previous) return;

        _logger?.SaveEvent(reading, "Status changed");
        _lastLogged[reading.DeviceId] = current;
    }

    // Uses the current values. Sensor.GetTelemetry() would read the next simulation record.
    private void Publish(Device device) =>
        _bus.Publish(device is Sensor s
            ? new TelemetryPayload(s.DeviceId, s.Value, s.Unit, s.Status, s.IsDataAvailable)
            { Timestamp = s.LastUpdated }
            : device.GetTelemetry());

    // A database problem is reported, but it does not stop the shop (REQ-NFR-REL-001).
    private static void TryLog(Action write)
    {
        try { write(); }
        catch (Exception ex) { Console.Error.WriteLine($"Database logging failed: {ex.Message}"); }
    }

    public bool Restock(string? itemId, int quantity, out string? error)
    {
        var shelf = Get<ShelfStockSensor>();
        if (!shelf.TryRestock(itemId, quantity, out error)) return false;

        Publish(shelf);
        TryLog(() => _logger?.SaveEvent(shelf.GetTelemetry(), $"Restocked {quantity} x {itemId}"));
        return true;
    }
}