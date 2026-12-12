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

var occupancy = new OccupancySensor(
    Path.Combine(smartShopDir, "Data", "occupancy_sensor.txt"));
var entranceLock = new EntranceLockController(
    Path.Combine(smartShopDir, "Data", "entrance_lock.txt"));

occupancy.ReadData();
entranceLock.ReadData();

// Checkout station (device 10): read on the same timer; admin commands also
// refresh the snapshot so the panel sees the confirmed state immediately.
var checkoutStation = new CheckoutStationController(
    Path.Combine(smartShopDir, "Data", "checkout_station.txt"));
var checkoutGate = new object(); // guards the controller: timer reads vs. admin commands
checkoutStation.ReadData();
var latestCheckout = CheckoutStationView.From(checkoutStation);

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

app.MapGet("/api/checkout-station", () =>
{
    lock (gate)
    {
        return Results.Ok(latestCheckout);
    }
});

// REQ-CTL-005: an administrator opens or closes the lane.
// REQ-CTL-007: a rejected command returns the unchanged confirmed state.
app.MapPost("/api/checkout-station/command", (CheckoutCommandBody? body) =>
{
    if (body is null || string.IsNullOrWhiteSpace(body.RequestedState))
    {
        return Results.BadRequest(new { error = "Send { requestedState: \"Open\" | \"Closed\", adminUserId }." });
    }

    CommandResult result;
    CheckoutStationView view;
    lock (checkoutGate)
    {
        result = checkoutStation.SetConfig(new CommandRequest(
            checkoutStation.DeviceId, body.RequestedState, body.AdminUserId ?? string.Empty));
        view = CheckoutStationView.From(checkoutStation);
    }
    lock (gate) { latestCheckout = view; }

    var payload = new { result.IsSuccess, result.ConfirmedState, result.ErrorMessage, Station = view };
    return result.IsSuccess ? Results.Ok(payload) : Results.UnprocessableEntity(payload);
});

app.MapPost("/api/checkout-station/resume", () =>
{
    CheckoutStationView view;
    lock (checkoutGate)
    {
        checkoutStation.ResumeSimulation();
        view = CheckoutStationView.From(checkoutStation);
    }
    lock (gate) { latestCheckout = view; }
    return Results.Ok(view);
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

        CheckoutStationView checkoutReading;
        lock (checkoutGate)
        {
            checkoutStation.ReadData();
            checkoutReading = CheckoutStationView.From(checkoutStation);
        }

        lock (gate)
        {
            latestOccupancy = occupancyReading;
            latestEntranceLock = lockReading;
            latestCheckout = checkoutReading;
        }
    }
}

/// <summary>Body of POST /api/checkout-station/command.</summary>
record CheckoutCommandBody(string? RequestedState, string? AdminUserId);

/// <summary>What the detail panel needs: the shared telemetry plus the readable state.</summary>
record CheckoutStationView(
    TelemetryPayload Telemetry,
    string State,
    bool IsManualOverride,
    string? LastReadError)
{
    public static CheckoutStationView From(CheckoutStationController station) => new(
        station.GetTelemetry(),
        station.GetConfig().State,
        station.IsManualOverride,
        station.LastReadError);
}
