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
