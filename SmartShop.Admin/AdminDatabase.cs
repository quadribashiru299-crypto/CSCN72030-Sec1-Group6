using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using SmartShop.Models;

namespace SmartShop.Admin;

public sealed class AdminDatabase
{
    private const string AdminRole = "Admin";
    private readonly string _connectionString;
    private readonly PasswordHasher<string> _hasher = new();

    public AdminDatabase(string path)
    {
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            ForeignKeys = true
        }.ToString();
    }

    public void Initialize(string schema, string? adminEmail, string? adminPassword)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = schema;
        command.ExecuteNonQuery();

        if (string.IsNullOrWhiteSpace(adminEmail) && string.IsNullOrEmpty(adminPassword))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(adminEmail) || adminPassword is null || adminPassword.Length < 12)
        {
            throw new InvalidOperationException("Set an admin email and a password of at least 12 characters.");
        }

        adminEmail = adminEmail.Trim();
        string id = Guid.NewGuid().ToString();
        using var transaction = connection.BeginTransaction();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Roles (Name) VALUES ($role) ON CONFLICT (Name) DO NOTHING;
            INSERT INTO Users (UserId, Email, PasswordHash, RoleId)
                SELECT $id, $email, $hash, RoleId FROM Roles WHERE Name = $role
                ON CONFLICT (Email) DO NOTHING;
            """;
        command.Parameters.AddWithValue("$role", AdminRole);
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$email", adminEmail);
        command.Parameters.AddWithValue("$hash", _hasher.HashPassword(id, adminPassword));
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public string? Authenticate(string email, string password)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT UserId, PasswordHash FROM Users WHERE Email = $email";
        command.Parameters.AddWithValue("$email", email.Trim());
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        string id = reader.GetString(0);
        try
        {
            return _hasher.VerifyHashedPassword(id, reader.GetString(1), password)
                == PasswordVerificationResult.Failed ? null : id;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public bool IsAdmin(string? userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return false;
        }

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT 1 FROM Users JOIN Roles USING (RoleId)
             WHERE UserId = $id AND Name = $role
            """;
        command.Parameters.AddWithValue("$id", userId);
        command.Parameters.AddWithValue("$role", AdminRole);
        return command.ExecuteScalar() is not null;
    }

    public long StartAudit(CommandRequest request, string? previousState)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO AuditTrail
                (AdminUserId, Action, Timestamp, DeviceId, RequestedState, PreviousState)
            VALUES ($actor, 'SetConfig', $timestamp, $device, $requested, $previous)
            RETURNING AuditId
            """;
        command.Parameters.AddWithValue("$actor", request.AdminUserId);
        command.Parameters.AddWithValue("$timestamp", request.Timestamp.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$device", request.DeviceId);
        command.Parameters.AddWithValue("$requested", request.RequestedState);
        command.Parameters.AddWithValue("$previous", (object?)previousState ?? DBNull.Value);
        return (long)command.ExecuteScalar()!;
    }

    public void FinishAudit(long auditId, CommandResult result)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE AuditTrail
            SET ConfirmedState = $confirmed, IsSuccess = $success, ErrorMessage = $error
            WHERE AuditId = $id
            """;
        command.Parameters.AddWithValue("$id", auditId);
        command.Parameters.AddWithValue("$confirmed", result.ConfirmedState == "Unknown"
            ? DBNull.Value : (object)result.ConfirmedState);
        command.Parameters.AddWithValue("$success", result.IsSuccess ? 1 : 0);
        command.Parameters.AddWithValue("$error", (object?)result.ErrorMessage ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    public long SaveEvent(TelemetryPayload reading, string message)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO EventLog (DeviceId, Timestamp, Value, Unit, Status, IsDataAvailable, Message)
            VALUES ($device, $timestamp, $value, $unit, $status, $available, $message)
            RETURNING EventId
            """;
        // An unavailable sensor has no new reading, so log when we noticed it.
        DateTime timestamp = DateTime.UtcNow;
        double? value = null;
        if (reading.IsDataAvailable)
        {
            timestamp = reading.Timestamp;
            value = reading.Value;
        }

        command.Parameters.AddWithValue("$device", reading.DeviceId);
        command.Parameters.AddWithValue("$timestamp", timestamp.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$value", (object?)value ?? DBNull.Value);
        command.Parameters.AddWithValue("$unit", reading.Unit);
        command.Parameters.AddWithValue("$status", reading.Status.ToString());
        command.Parameters.AddWithValue("$available", reading.IsDataAvailable ? 1 : 0);
        command.Parameters.AddWithValue("$message", message);
        return (long)command.ExecuteScalar()!;
    }

    public (IReadOnlyList<SensorEventRow> Events, IReadOnlyList<CommandAuditRow> Commands) ReadRecentLogs()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT EventId, DeviceId, Timestamp, Value, Unit, Status, COALESCE(Message, '')
            FROM EventLog ORDER BY EventId DESC LIMIT 20
            """;
        var events = new List<SensorEventRow>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                events.Add(new SensorEventRow(reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetDouble(3), reader.GetString(4),
                    reader.GetString(5), reader.GetString(6)));
            }
        }

        command.CommandText = """
            SELECT AuditId, DeviceId, AdminUserId, COALESCE(RequestedState, ''),
                   ConfirmedState, IsSuccess, COALESCE(ErrorMessage, '')
            FROM AuditTrail ORDER BY AuditId DESC LIMIT 10
            """;
        var commands = new List<CommandAuditRow>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                commands.Add(new CommandAuditRow(reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2),
                    reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetBoolean(5), reader.GetString(6)));
            }
        }

        return (events, commands);
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}

public sealed record SensorEventRow(long Id, int DeviceId, string Timestamp, double? Value,
    string Unit, string Status, string Message);

public sealed record CommandAuditRow(long Id, int DeviceId, string Actor, string RequestedState,
    string? ConfirmedState, bool? Success, string Error)
{
    public string DisplayOutcome() => Success switch
    {
        true => "Confirmed",
        false => Error,
        null => "Pending"
    };
}
