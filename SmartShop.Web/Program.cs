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
// SQLite history (EventLog + AuditTrail). The dashboard still runs if the database can't open.
SmartShop.Storage.Logger? logger = null;
try
{
    logger = new SmartShop.Storage.Logger(Path.Combine(app.Environment.ContentRootPath, "smartshop.db"));
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "SQLite logging is off");
}
var hub = new DeviceHub(dataDirectory, logger);
var gate = new object();

app.MapGet("/api/control-mode", () =>
{
    lock (gate) { return Results.Ok(new { mode = hub.Mode }); }
});

app.MapPost("/api/control-mode", (ModeRequest request) =>
{
    lock (gate)
    {
        if (request.Mode is not ("Manual" or "Automatic"))
            return Results.BadRequest(new { message = "Choose Manual or Automatic." });

        hub.SetMode(request.Mode);
        return Results.Ok(new { mode = hub.Mode });
    }
});

app.MapGet("/api/devices", () =>
{
    lock (gate)
    {
        return Results.Ok(hub.Snapshot());
    }
});

app.MapGet("/api/devices/{id:int}", (int id) =>
{
    lock (gate)
    {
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
            request.AdminUserId?.Trim() ?? string.Empty);

        return result.IsSuccess ? Results.Ok(result) : Results.Conflict(result);
    }
});

// Checkout lane back to its simulation file after an admin override.
app.MapPost("/api/checkout-station/resume", (ResumeRequest? request) =>
{
    lock (gate)
    {
        var result = hub.ResumeCheckout(request?.AdminUserId?.Trim() ?? string.Empty);
        return result.IsSuccess ? Results.Ok(result) : Results.Conflict(result);
    }
});

var shelf = hub.Devices.OfType<SmartShop.Devices.ShelfStockSensor>().Single();

app.MapPost("/api/restock", (RestockRequest request) =>
{
    lock (gate)
    {
        if (!shelf.TryRestock(request.ItemId, request.Quantity, out var error))
            return Results.BadRequest(new { message = error });

        return Results.Ok(new { stock = shelf.GetInventory()[request.ItemId!] });
    }
});

app.MapGet("/api/kiosk/inventory", () =>
{
    lock (gate)
    {
        return Results.Ok(shelf.GetInventory().ToDictionary(pair => pair.Key, pair => pair.Value));
    }
});

app.MapGet("/api/events", (int? limit) =>
{
    lock (gate)
    {
        return Results.Ok(hub.Events.Recent(limit ?? 50));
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
        return Results.Ok(hub.FindSnapshot(5));
    }
});

app.MapGet("/api/entrance-lock", () =>
{
    lock (gate)
    {
        return Results.Ok(hub.FindSnapshot(11));
    }
});

// Only the timer advances the simulation, regardless of browser count.
hub.Refresh();
hub.RecordChanges();
using var clock = new PeriodicTimer(TimeSpan.FromSeconds(10));
var sampling = SampleAsync();
try
{
    await app.RunAsync();
}
finally
{
    clock.Dispose();
    await sampling;
}

async Task SampleAsync()
{
    try
    {
        while (await clock.WaitForNextTickAsync())
        {
            lock (gate) { hub.Refresh(); hub.RecordChanges(); }
        }
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Device sampling stopped");
        app.Lifetime.StopApplication();
        throw;
    }
}

internal record ModeRequest(string? Mode);

internal record CommandRequestDto(int DeviceId, string? RequestedState, string? AdminUserId);

internal record ResumeRequest(string? AdminUserId);

internal record PurchaseRequestDto(string? ItemId, int StationId);


internal record RestockRequest(string? ItemId, int Quantity);
