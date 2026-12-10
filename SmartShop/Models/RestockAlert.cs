namespace SmartShop.Models;

/// <summary>
/// A per-item shelf level that needs administrative attention (REQ-CTL-008).
/// Normal items are still returned by the sensor so the HMI can paint the full
/// catalog; only Warning/Critical items are surfaced as restock alarms.
/// </summary>
public record RestockAlert(
    string ItemId,
    string Name,
    int Stock,
    int WarningAt,
    string Level)
{
    public const string LevelNormal = "Normal";
    public const string LevelWarning = "Warning";
    public const string LevelCritical = "Critical";
}
