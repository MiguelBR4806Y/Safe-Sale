using System;
using System.Collections.Generic;
using MySqlConnector;

namespace SS.Data;

public class SettingsRepository
{
    private readonly string _connectionString;

    public SettingsRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public string Get(string key, string fallback = "")
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT setting_value FROM settings WHERE setting_key = @key";
        cmd.Parameters.AddWithValue("@key", key);
        var value = cmd.ExecuteScalar();
        return value == null || value == DBNull.Value ? fallback : Convert.ToString(value) ?? fallback;
    }

    public void Set(string key, string value)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO settings (setting_key, setting_value)
            VALUES (@key, @value)
            ON DUPLICATE KEY UPDATE setting_value = VALUES(setting_value)";
        cmd.Parameters.AddWithValue("@key", key);
        cmd.Parameters.AddWithValue("@value", value ?? "");
        cmd.ExecuteNonQuery();
    }

    public Dictionary<string, string> GetAll()
    {
        var result = new Dictionary<string, string>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT setting_key, setting_value FROM settings";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result[reader.GetString(0)] = reader.IsDBNull(1) ? "" : reader.GetString(1);
        return result;
    }
}
