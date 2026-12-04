using System.Security.Claims;
using Microsoft.Data.Sqlite;
using SmartShop.Core;
using SmartShop.Models;

namespace SmartShop.Admin;

public sealed class CommandPipeline(AdminDatabase database, ILogger<CommandPipeline> logger)
{
    public (bool Authorized, CommandResult Result, long? AuditId) Execute(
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
            try
            {
                database.FinishAudit(auditId, result);
            }
            catch (SqliteException exception)
            {
                logger.LogError(exception, "SQLite could not save the outcome of command audit {AuditId}.", auditId);
                return (isAdmin, result, null);
            }

            return (isAdmin, result, auditId);
        }
    }
}
