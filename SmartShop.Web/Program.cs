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

        lock (gate)
        {
            latestOccupancy = occupancyReading;
            latestEntranceLock = lockReading;
        }
    }
}
