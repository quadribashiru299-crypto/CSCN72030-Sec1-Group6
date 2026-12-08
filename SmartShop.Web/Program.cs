using Microsoft.Extensions.FileProviders;
using SmartShop.Devices;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var smartShopDir = Path.GetFullPath(
    Path.Combine(app.Environment.ContentRootPath, "..", "SmartShop"));

using var uiFiles = new PhysicalFileProvider(Path.Combine(smartShopDir, "UI"));
var defaultFiles = new DefaultFilesOptions { FileProvider = uiFiles };
defaultFiles.DefaultFileNames.Clear();
defaultFiles.DefaultFileNames.Add("floorplan.html");

app.UseDefaultFiles(defaultFiles);
app.UseStaticFiles(new StaticFileOptions { FileProvider = uiFiles });

var occupancy = new OccupancySensor(
    Path.Combine(smartShopDir, "Data", "occupancy_sensor.txt"));
var entranceLock = new EntranceLockController(
    Path.Combine(smartShopDir, "Data", "entrance_lock.txt"));

occupancy.ReadData();
entranceLock.ReadData();

// Two-state controllers with detail-panel controls (REQ-CTL-005, REQ-CTL-007).
// Each is sampled on the same timer below; admin commands refresh it immediately.
var checkoutStation = new CheckoutStationController(
    Path.Combine(smartShopDir, "Data", "checkout_station.txt"));
var checkoutLive = new LiveController(checkoutStation,
    () => checkoutStation.IsManualOverride, checkoutStation.ResumeSimulation, () => checkoutStation.LastReadError);

var alarm = new AlarmController(
    Path.Combine(smartShopDir, "Data", "alarm_controller.txt"));
var alarmLive = new LiveController(alarm,
    () => alarm.IsManualOverride, alarm.ResumeSimulation, () => alarm.LastReadError);

// Ventilation (device 09) has no simulation file yet, so it holds whatever an
// administrator last set: mode (Off/Auto/Cool/Boost/Heat) and fan speed 0-100 %.
// TODO: add Data/ventilation_controller.txt + override/resume once the controller supports it.
var ventilation = new VentilationController(9, "Ventilation", "Auto", 60);
var ventilationLive = new LiveController(ventilation,
    () => false, () => { }, () => null);

var latestOccupancy = occupancy.GetTelemetry();
var latestEntranceLock = entranceLock.GetTelemetry();
var gate = new object();

app.MapGet("/api/occupancy", () =>
{
    lock (gate)
    {
        return Results.Ok(latestOccupancy);
    }
});

app.MapGet("/api/entrance-lock", () =>
{
    lock (gate)
    {
        return Results.Ok(latestEntranceLock);
    }
});

checkoutLive.Map(app, "/api/checkout-station");
alarmLive.Map(app, "/api/alarm");
ventilationLive.Map(app, "/api/ventilation");

using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
var sampling = SampleDevicesAsync();

try
{
    await app.RunAsync();
}
finally
{
    timer.Dispose();
    await sampling;
}

async Task SampleDevicesAsync()
{
    while (await timer.WaitForNextTickAsync())
    {
        occupancy.ReadData();
        entranceLock.ReadData();

        var occupancyReading = occupancy.GetTelemetry();
        var lockReading = entranceLock.GetTelemetry();

        checkoutLive.Sample();
        alarmLive.Sample();

        lock (gate)
        {
            latestOccupancy = occupancyReading;
            latestEntranceLock = lockReading;
        }
    }
}
