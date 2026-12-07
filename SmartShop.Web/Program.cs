using Microsoft.Extensions.FileProviders;
using SmartShop.Devices;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var smartShopDir = Path.GetFullPath(
    Path.Combine(app.Environment.ContentRootPath, "..", "SmartShop"));

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(Path.Combine(smartShopDir, "UI"))
});

var occupancy = new OccupancySensor(
    Path.Combine(smartShopDir, "Data", "occupancy_sensor.txt"));

var gate = new object();

app.MapGet("/api/occupancy", () =>
{
    lock (gate)
    {
        occupancy.ReadData();
        return Results.Ok(occupancy.GetTelemetry());
    }
});
var entranceLock = new EntranceLockController(
    Path.Combine(smartShopDir, "Data", "entrance_lock.txt"));
var entranceLockGate = new object();

app.MapGet("/api/entrance-lock", () =>
{
    lock (entranceLockGate)
    {
        entranceLock.ReadData();
        return Results.Ok(entranceLock.GetTelemetry());
    }
});
app.Run();