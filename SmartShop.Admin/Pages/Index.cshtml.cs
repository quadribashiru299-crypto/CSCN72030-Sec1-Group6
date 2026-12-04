using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.Sqlite;
using SmartShop.Devices;

namespace SmartShop.Admin.Pages;

public sealed class IndexModel(
    AdminDatabase database,
    StoreSimulation simulation,
    ILogger<IndexModel> logger) : PageModel
{
    public DashboardSnapshot Snapshot => simulation.Snapshot();
    public bool CanControlDevices { get; private set; }
    public IReadOnlyList<SensorEventRow> Events { get; private set; } = [];
    public IReadOnlyList<CommandAuditRow> Commands { get; private set; } = [];
    public string? LogError { get; private set; }
    public string EmptyLogMessage => LogError ?? "No records yet.";

    public void OnGet() => LoadLogs();

    public IActionResult OnGetDashboard()
    {
        LoadLogs();
        return Partial("_Dashboard", this);
    }

    public IActionResult OnGetSnapshot()
    {
        LoadLogs();
        var snapshot = simulation.Snapshot();
        if (!CanControlDevices)
        {
            return new JsonResult(new { snapshot });
        }

        if (LogError is not null)
        {
            return new JsonResult(new { snapshot, logError = LogError });
        }

        return new JsonResult(new { snapshot, events = Events, commands = Commands });
    }

    [TempData]
    public string? Message { get; set; }

    public async Task<IActionResult> OnPostLoginAsync(string? email, string? password)
    {
        string? id = email is null || password is null ? null : database.Authenticate(email, password);
        if (id is null)
        {
            Message = "The email or password was incorrect.";
            return RedirectToPage();
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id)], CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        await HttpContext.SignOutAsync();
        return RedirectToPage();
    }

    public IActionResult OnPostAlarm(string? requestedState) =>
        OnPostCommand(AlarmController.DefaultDeviceId, requestedState);

    public IActionResult OnPostCommand(int deviceId, string? requestedState)
    {
        try
        {
            var command = simulation.ExecuteCommand(User, deviceId, requestedState ?? string.Empty);
            if (command is null)
            {
                return NotFound();
            }

            if (!command.Authorized)
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            string label = deviceId == AlarmController.DefaultDeviceId ? "Alarm" : "Device";
            var result = command.Result;
            string outcome = result.IsSuccess
                ? $"{label} confirmed {result.ConfirmedState}."
                : result.ErrorMessage ?? $"{label} rejected the command.";
            string audit = command.AuditId is long id
                ? $"Saved audit entry #{id}."
                : "SQLite could not save the audit outcome.";
            Message = $"{outcome} {audit}";
            return RedirectToPage();
        }
        catch (SqliteException exception)
        {
            logger.LogError(exception, "Could not record the command for device {DeviceId}.", deviceId);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The audit log is unavailable. No device command was sent.");
        }
    }

    public IActionResult OnPostPurchase(string? itemId)
    {
        Message = simulation.SimulatePurchase(itemId);
        return RedirectToPage();
    }

    private void LoadLogs()
    {
        Response.Headers.CacheControl = "no-store";
        CanControlDevices = database.IsAdmin(User.FindFirstValue(ClaimTypes.NameIdentifier));
        if (!CanControlDevices)
        {
            return;
        }

        try
        {
            (Events, Commands) = database.ReadRecentLogs();
        }
        catch (SqliteException exception)
        {
            logger.LogError(exception, "Could not load the SQLite logs.");
            LogError = "SQLite logs are unavailable.";
        }
    }
}
