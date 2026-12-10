using Microsoft.Extensions.FileProviders;
using SmartShop.Web;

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

var dataDirectory = Path.Combine(smartShopDir, "Data");
var hub = new DeviceHub(dataDirectory);
var gate = new object();

app.MapGet("/api/devices", () =>
{
    lock (gate)
    {
        hub.Refresh();
        return Results.Ok(hub.Snapshot());
    }
});

app.MapGet("/api/devices/{id:int}", (int id) =>
{
    lock (gate)
    {
        hub.Refresh();
        var device = hub.FindSnapshot(id);
        return device is null
            ? Results.NotFound(new { message = $"Device {id} was not found." })
            : Results.Ok(device);
    }
});

app.MapPost("/api/command", (CommandRequestDto request) =>
{
    lock (gate)
    {
        var result = hub.SendCommand(
            request.DeviceId,
            request.RequestedState ?? string.Empty,
            string.IsNullOrWhiteSpace(request.AdminUserId) ? "admin-01" : request.AdminUserId.Trim());

        return result.IsSuccess ? Results.Ok(result) : Results.Conflict(result);
    }
});

app.MapGet("/api/kiosk/inventory", () =>
{
    lock (gate)
    {
        return Results.Ok(hub.Inventory());
    }
});

app.MapGet("/api/restock-alerts", () =>
{
    lock (gate)
    {
        return Results.Ok(hub.RestockAlerts());
    }
});

app.MapPost("/api/kiosk/purchase", (PurchaseRequestDto request) =>
{
    lock (gate)
    {
        var result = hub.Purchase(
            request.ItemId ?? string.Empty,
            request.StationId <= 0 ? 1 : request.StationId);

        return result.IsSuccess ? Results.Ok(result) : Results.Conflict(result);
    }
});

// Compatibility endpoints used by earlier floor-plan revisions.
app.MapGet("/api/occupancy", () =>
{
    lock (gate)
    {
        hub.Refresh();
        return Results.Ok(hub.FindSnapshot(5));
    }
});

app.MapGet("/api/entrance-lock", () =>
{
    lock (gate)
    {
        hub.Refresh();
        return Results.Ok(hub.FindSnapshot(11));
    }
});

app.Run();

internal record CommandRequestDto(int DeviceId, string? RequestedState, string? AdminUserId);

internal record PurchaseRequestDto(string? ItemId, int StationId);
