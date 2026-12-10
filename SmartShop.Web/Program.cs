using Microsoft.Extensions.FileProviders;
using SmartShop.Devices;
using SmartShop.Models;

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

var dataDir = Path.Combine(smartShopDir, "Data");
var occupancy = new OccupancySensor(Path.Combine(dataDir, "occupancy_sensor.txt"));
var smoke = new SmokeDetector(Path.Combine(dataDir, "smoke_detector.txt"));
var temperature = new StoreTemperatureSensor(Path.Combine(dataDir, "store_temperature_sensor.txt"));

var entranceLock = new EntranceLockController();
var alarm = new AlarmController();
var ventilation = new VentilationController(VentilationController.DefaultDeviceId, "Ventilation", "Auto", 0);

var latest = SampleDevices();
var gate = new object();

app.MapGet("/api/occupancy", () =>
{
    lock (gate)
    {
        return Results.Ok(latest.Occupancy);
    }
});

app.MapGet("/api/entrance-lock", () =>
{
    lock (gate)
    {
        return Results.Ok(latest.EntranceLock);
    }
});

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

(TelemetryPayload Occupancy, TelemetryPayload EntranceLock) SampleDevices()
{
    // Temperature reads its next sample inside GetTelemetry.
    occupancy.ReadData();
    var occupancyReading = occupancy.GetTelemetry();
    entranceLock.ApplyOccupancy(occupancyReading);
    smoke.ReadData();
    alarm.ApplySmoke(smoke.GetTelemetry());
    ventilation.ApplyTemperature(temperature.GetTelemetry(), temperature.Thresholds);

    return (occupancyReading, entranceLock.GetTelemetry());
}

async Task SampleDevicesAsync()
{
    while (await timer.WaitForNextTickAsync())
    {
        var readings = SampleDevices();

        lock (gate)
        {
            latest = readings;
        }
    }
}
