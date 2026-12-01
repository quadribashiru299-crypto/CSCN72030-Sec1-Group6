using System.Security.Claims;
using SmartShop.Core;
using SmartShop.Models;

namespace SmartShop.Admin;

public sealed class CommandPipeline(AdminDatabase database)
{
    public (bool Authorized, CommandResult Result, long AuditId) Execute(
        ClaimsPrincipal principal, Controller device, string requestedState)
    {
        string? userId = principal.Identity?.IsAuthenticated == true
            ? principal.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;

        lock (device)
        {
            bool isAdmin = database.IsAdmin(userId);
            var request = new CommandRequest(device.DeviceId, requestedState, userId ?? "Unauthenticated");
            long auditId = database.StartAudit(request, isAdmin ? device.CurrentConfig.State : null);
            CommandResult result = isAdmin
                ? device.SetConfig(request)
                : new CommandResult(false, "Unknown", "An administrator is required.");
            database.FinishAudit(auditId, result);
            return (isAdmin, result, auditId);
        }
    }
}
