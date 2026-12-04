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
    public bool CanControlDevices => database.IsAdmin(User.FindFirstValue(ClaimTypes.NameIdentifier));

    public IActionResult OnGetSnapshot()
    {
        Response.Headers.CacheControl = "no-store";
        var snapshot = simulation.Snapshot();
        if (!CanControlDevices)
        {
            return new JsonResult(new { snapshot });
        }

        try
        {
            var (events, commands) = database.ReadRecentLogs();
            return new JsonResult(new { snapshot, events, commands });
        }
        catch (SqliteException exception)
        {
            logger.LogError(exception, "Could not load the SQLite logs.");
            return new JsonResult(new { snapshot, logError = "SQLite logs are unavailable." });
        }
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

            var (authorized, result, auditId) = command.Value;
            if (!authorized)
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            string label = deviceId == AlarmController.DefaultDeviceId ? "Alarm" : "Device";
            string outcome = result.IsSuccess
                ? $"{label} confirmed {result.ConfirmedState}."
                : result.ErrorMessage ?? $"{label} rejected the command.";
            string audit = auditId is long id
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
}
