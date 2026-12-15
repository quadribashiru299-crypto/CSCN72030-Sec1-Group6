namespace SmartShop.Web;

/// <summary>One line in the dashboard's Event log.</summary>
/// <param name="Kind">alert, command or system (decides the tab).</param>
/// <param name="Level">crit, warn, info, cmd or reject (decides the colour).</param>
public sealed record LogEntry(
    long Id, DateTime Timestamp, string Kind, string Level, int? DeviceId, string Title, string Detail);

/// <summary>
/// Keeps the most recent events in memory for the dashboard. The full history
/// is also written to SQLite by <see cref="SmartShop.Storage.Logger"/>.
/// </summary>
public sealed class EventFeed
{
    private const int Capacity = 100;
    private readonly LinkedList<LogEntry> _entries = new();
    private long _nextId = 1;

    public void Add(string kind, string level, int? deviceId, string title, string detail)
    {
        _entries.AddFirst(new LogEntry(_nextId++, DateTime.UtcNow, kind, level, deviceId, title, detail));
        if (_entries.Count > Capacity) _entries.RemoveLast();
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<LogEntry> Recent(int limit) =>
        _entries.Take(Math.Clamp(limit, 1, Capacity)).ToList();
}
