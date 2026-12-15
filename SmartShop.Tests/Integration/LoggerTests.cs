using Microsoft.Data.Sqlite;
using SmartShop.Models;
using SmartShop.Storage;

namespace SmartShop.Tests.Integration;

public sealed class LoggerTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("smartshop-logger-");
    private string DatabasePath => Path.Combine(_folder.FullName, "smartshop.db");

    [Fact]
    public void SaveEvent_KeepsTheWarningWhenTheDatabaseIsReopened()
    {
        var reading = new TelemetryPayload(7, 42, "ppm", DeviceStatus.Warning);
        long eventId = new Logger(DatabasePath).SaveEvent(reading, "Smoke warning");

        var reopened = new Logger(DatabasePath);
        Assert.Equal("Smoke warning", ReadValue("SELECT Message FROM EventLog WHERE EventId = $id", eventId));
        Assert.Equal("Warning", ReadValue("SELECT Status FROM EventLog WHERE EventId = $id", eventId));
        Assert.Equal(42d, ReadValue("SELECT Value FROM EventLog WHERE EventId = $id", eventId));
    }

    [Fact]
    public void SaveEvent_DoesNotStoreAStaleValueWhenAReadingFails()
    {
        var reading = new TelemetryPayload(7, 42, "ppm", DeviceStatus.Warning, isDataAvailable: false);
        long eventId = new Logger(DatabasePath).SaveEvent(reading, "Read failed");

        Assert.Equal(DBNull.Value, ReadValue("SELECT Value FROM EventLog WHERE EventId = $id", eventId));
        Assert.Equal(0L, ReadValue("SELECT IsDataAvailable FROM EventLog WHERE EventId = $id", eventId));
    }

    [Theory]
    [InlineData(true, "Active", null)]
    [InlineData(false, "Unknown", "Command rejected")]
    public void FinishAudit_SavesTheCommandOutcome(bool success, string state, string? error)
    {
        var logger = new Logger(DatabasePath);
        long auditId = logger.StartAudit(new CommandRequest(12, "Active", "admin-01"), "Inactive");

        Assert.Equal("Inactive", ReadValue("SELECT PreviousState FROM AuditTrail WHERE AuditId = $id", auditId));
        Assert.Equal(DBNull.Value, ReadValue("SELECT IsSuccess FROM AuditTrail WHERE AuditId = $id", auditId));

        logger.FinishAudit(auditId, new CommandResult(success, state, error));

        object expectedState = success ? state : DBNull.Value;
        Assert.Equal(expectedState, ReadValue("SELECT ConfirmedState FROM AuditTrail WHERE AuditId = $id", auditId));
        Assert.Equal(success ? 1L : 0L, ReadValue("SELECT IsSuccess FROM AuditTrail WHERE AuditId = $id", auditId));
        Assert.Equal((object?)error ?? DBNull.Value, ReadValue("SELECT ErrorMessage FROM AuditTrail WHERE AuditId = $id", auditId));
    }

    private object? ReadValue(string sql, long id)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath
        }.ToString());
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", id);
        connection.Open();
        return command.ExecuteScalar();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _folder.Delete(recursive: true);
    }
}
