using System;
using System.Collections.ObjectModel;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class UserRepository
{
    private readonly string _connectionString;

    public UserRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    private const string SelectSql = @"
        SELECT id, username, password_hash, role, modules, commission_pct, created_at
        FROM users";

    public ObservableCollection<User> GetAll()
    {
        var result = new ObservableCollection<User>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + " ORDER BY role, username";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public User? GetByUsername(string username)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + " WHERE username = @username";
        cmd.Parameters.AddWithValue("@username", username);

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public User? GetById(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + " WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public void Add(User user)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO users (username, password_hash, role, modules, commission_pct)
            VALUES (@username, @password_hash, @role, @modules, @commission_pct)";
        cmd.Parameters.AddWithValue("@username", user.Username);
        cmd.Parameters.AddWithValue("@password_hash", user.PasswordHash);
        cmd.Parameters.AddWithValue("@role", user.Role);
        cmd.Parameters.AddWithValue("@modules", string.IsNullOrWhiteSpace(user.Modules) ? "ventas" : user.Modules);
        cmd.Parameters.AddWithValue("@commission_pct", user.CommissionPct);

        cmd.ExecuteNonQuery();
        user.Id = (int)cmd.LastInsertedId;
    }

    public void Update(User user)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE users
            SET username = @username, password_hash = @password_hash, role = @role,
                modules = @modules, commission_pct = @commission_pct
            WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", user.Id);
        cmd.Parameters.AddWithValue("@username", user.Username);
        cmd.Parameters.AddWithValue("@password_hash", user.PasswordHash);
        cmd.Parameters.AddWithValue("@role", user.Role);
        cmd.Parameters.AddWithValue("@modules", string.IsNullOrWhiteSpace(user.Modules) ? "ventas" : user.Modules);
        cmd.Parameters.AddWithValue("@commission_pct", user.CommissionPct);
        cmd.ExecuteNonQuery();
    }

    public bool HasUsers()
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM users";

        long count = (long)cmd.ExecuteScalar()!;
        return count > 0;
    }

    private static User Read(MySqlDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Username = reader.GetString(1),
        PasswordHash = reader.GetString(2),
        Role = reader.GetString(3),
        Modules = reader.IsDBNull(4) ? "ventas" : reader.GetString(4),
        CommissionPct = reader.IsDBNull(5) ? 0m : reader.GetDecimal(5),
        CreatedAt = reader.GetDateTime(6)
    };
}
