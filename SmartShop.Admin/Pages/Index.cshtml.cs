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
    AlarmController alarm,
    CommandPipeline commands,
    ILogger<IndexModel> logger) : PageModel
{
    public string AlarmState => alarm.GetConfig().State ?? "Unknown";
    public bool CanControlAlarm => database.IsAdmin(User.FindFirstValue(ClaimTypes.NameIdentifier));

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

    public IActionResult OnPostAlarm(string? requestedState)
    {
        try
        {
            var (authorized, result, auditId) = commands.Execute(User, alarm, requestedState ?? string.Empty);
            if (!authorized)
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            Message = result.IsSuccess
                ? $"Alarm confirmed {result.ConfirmedState}. Saved audit entry #{auditId}."
                : result.ErrorMessage;
            return RedirectToPage();
        }
        catch (SqliteException exception)
        {
            logger.LogError(exception, "Could not record the alarm command.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "The audit log is unavailable. Check the current alarm state before retrying.");
        }
    }
}
