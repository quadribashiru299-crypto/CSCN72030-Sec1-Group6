using System.Globalization;
using Microsoft.Data.Sqlite;
using SmartShop.Models;

namespace SmartShop.Storage;

public sealed class Logger
{
    private readonly string _connectionString;

    public Logger(string databasePath)
    {
        string fullPath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            ForeignKeys = true
        }.ToString();

        using var connection = new SqliteConnection(_connectionString);
        using var command = connection.CreateCommand();
        command.CommandText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Storage", "schema.sql"));
        connection.Open();
        command.ExecuteNonQuery();
    }

    public long SaveEvent(TelemetryPayload reading, string? message = null)
    {
        using var connection = new SqliteConnection(_connectionString);
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO EventLog (DeviceId, Timestamp, Value, Unit, Status, IsDataAvailable, Message)
            VALUES ($device, $time, $value, $unit, $status, $available, $message)
            RETURNING EventId
            """;

        // An unavailable reading may contain a stale value. Record the failure time instead.
        DateTime timestamp = reading.IsDataAvailable ? reading.Timestamp : DateTime.UtcNow;
        double? value = reading.IsDataAvailable ? reading.Value : null;
        command.Parameters.AddWithValue("$device", reading.DeviceId);
        command.Parameters.AddWithValue("$time", timestamp.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$value", (object?)value ?? DBNull.Value);
        command.Parameters.AddWithValue("$unit", reading.Unit);
        command.Parameters.AddWithValue("$status", reading.Status.ToString());
        command.Parameters.AddWithValue("$available", reading.IsDataAvailable ? 1 : 0);
        command.Parameters.AddWithValue("$message", (object?)message ?? DBNull.Value);

        connection.Open();
        return (long)command.ExecuteScalar()!;
    }

    // Save the attempt first so it is recorded even if there is no result yet.
    public long StartAudit(CommandRequest request, string? previousState)
    {
        using var connection = new SqliteConnection(_connectionString);
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO AuditTrail (AdminUserId, Action, Timestamp, DeviceId, RequestedState, PreviousState)
            VALUES ($actor, 'SetConfig', $time, $device, $requested, $previous)
            RETURNING AuditId
            """;
        command.Parameters.AddWithValue("$actor", request.AdminUserId);
        command.Parameters.AddWithValue("$time", request.Timestamp.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$device", request.DeviceId);
        command.Parameters.AddWithValue("$requested", request.RequestedState);
        command.Parameters.AddWithValue("$previous", (object?)previousState ?? DBNull.Value);

        connection.Open();
        return (long)command.ExecuteScalar()!;
    }

    public void FinishAudit(long auditId, CommandResult result)
    {
        using var connection = new SqliteConnection(_connectionString);
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE AuditTrail
            SET ConfirmedState = $confirmed, IsSuccess = $success, ErrorMessage = $error
            WHERE AuditId = $id
            """;
        string? confirmedState = result.ConfirmedState == "Unknown" ? null : result.ConfirmedState;
        command.Parameters.AddWithValue("$id", auditId);
        command.Parameters.AddWithValue("$confirmed", (object?)confirmedState ?? DBNull.Value);
        command.Parameters.AddWithValue("$success", result.IsSuccess ? 1 : 0);
        command.Parameters.AddWithValue("$error", (object?)result.ErrorMessage ?? DBNull.Value);

        connection.Open();
        command.ExecuteNonQuery();
    }
}
