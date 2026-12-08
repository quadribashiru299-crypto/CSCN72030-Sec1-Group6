using SmartShop.Core;
using SmartShop.Models;

/// <summary>
/// Serves one two-state controller (checkout station, alarm, …) to the floor plan
/// detail panel. The server timer calls <see cref="Sample"/>; admin commands go
/// through <see cref="Map"/>'s POST routes and refresh the snapshot immediately,
/// so the panel only ever shows a state the controller has confirmed (REQ-CTL-007).
/// </summary>
sealed class LiveController
{
    private readonly Controller _device;
    private readonly Func<bool> _isManualOverride;
    private readonly Action _resumeSimulation;
    private readonly Func<string?> _lastReadError;
    private readonly object _gate = new();
    private ControllerView _latest;

    public LiveController(
        Controller device,
        Func<bool> isManualOverride,
        Action resumeSimulation,
        Func<string?> lastReadError)
    {
        _device = device;
        _isManualOverride = isManualOverride;
        _resumeSimulation = resumeSimulation;
        _lastReadError = lastReadError;
        _device.ReadData();
        _latest = Snapshot();
    }

    public ControllerView Latest
    {
        get { lock (_gate) { return _latest; } }
    }

    /// <summary>Reads the next simulated record (ignored by the device while overridden).</summary>
    public void Sample()
    {
        lock (_gate)
        {
            _device.ReadData();
            _latest = Snapshot();
        }
    }

    /// <summary>
    /// GET {route} → latest snapshot.
    /// POST {route}/command { requestedState, adminUserId } → 200 confirmed, 422 rejected (state unchanged).
    /// POST {route}/resume → hand the device back to its simulation file.
    /// </summary>
    public void Map(WebApplication app, string route)
    {
        app.MapGet(route, () => Results.Ok(Latest));

        app.MapPost($"{route}/command", (ControllerCommandBody? body) =>
        {
            if (body is null || string.IsNullOrWhiteSpace(body.RequestedState))
            {
                return Results.BadRequest(new { error = "Send { requestedState, adminUserId }." });
            }

            CommandResult result;
            ControllerView view;
            lock (_gate)
            {
                result = _device.SetConfig(new CommandRequest(
                    _device.DeviceId, body.RequestedState, body.AdminUserId ?? string.Empty));
                view = _latest = Snapshot();
            }

            var payload = new { result.IsSuccess, result.ConfirmedState, result.ErrorMessage, Device = view };
            return result.IsSuccess ? Results.Ok(payload) : Results.UnprocessableEntity(payload);
        });

        app.MapPost($"{route}/resume", () =>
        {
            lock (_gate)
            {
                _resumeSimulation();
                return Results.Ok(_latest = Snapshot());
            }
        });
    }

    private ControllerView Snapshot()
    {
        var config = _device.GetConfig();
        return new(
            _device.GetTelemetry(),
            config.State,
            config.Value,
            DateTime.SpecifyKind(_device.LastUpdated, DateTimeKind.Utc),
            _isManualOverride(),
            _lastReadError());
    }
}

/// <summary>Body of POST {route}/command.</summary>
record ControllerCommandBody(string? RequestedState, string? AdminUserId);

/// <summary>What the detail panel needs: the shared telemetry plus the readable state.</summary>
/// ConfigValue is the configured setting (e.g. fan speed %), which can differ from the
/// telemetry value (a fan that is Off reports 0 but keeps its configured speed).
/// LastChanged is when the controller last confirmed a reading or command.
record ControllerView(
    TelemetryPayload Telemetry,
    string? State,
    int? ConfigValue,
    DateTime LastChanged,
    bool IsManualOverride,
    string? LastReadError);
