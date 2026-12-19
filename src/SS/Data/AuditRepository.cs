using System;
using System.Collections.ObjectModel;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class AuditRepository
{
    private readonly string _connectionString;

    public AuditRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public static void Log(int? userId, string kind, string entity, int? entityId, string detail)
    {
        try
        {
            using var conn = new MySqlConnection(DatabaseConfig.ConnectionString);
            conn.Open();
            Log(conn, null, userId, kind, entity, entityId, detail);
        }
        catch
        {
            // La auditoría nunca debe interrumpir la operación principal.
        }
    }

    public static void Log(MySqlConnection conn, MySqlTransaction? tx, int? userId, string kind,
        string entity, int? entityId, string detail)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
            INSERT INTO events (user_id, kind, entity, entity_id, detail)
            VALUES (@user_id, @kind, @entity, @entity_id, @detail)";
        cmd.Parameters.AddWithValue("@user_id", userId.HasValue ? (object)userId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@kind", kind);
        cmd.Parameters.AddWithValue("@entity", entity);
        cmd.Parameters.AddWithValue("@entity_id", entityId.HasValue ? (object)entityId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@detail", detail ?? "");
        cmd.ExecuteNonQuery();
    }

    public ObservableCollection<AuditEvent> GetAll(int limit = 500, string? kind = null, string? search = null)
    {
        var result = new ObservableCollection<AuditEvent>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT e.id, e.user_id, COALESCE(u.username, 'Sistema'), e.kind, e.entity,
                   e.entity_id, e.detail, e.created_at
            FROM events e
            LEFT JOIN users u ON u.id = e.user_id
            WHERE (@kind IS NULL OR e.kind = @kind)
              AND (@search IS NULL OR e.detail LIKE @search OR e.entity LIKE @search)
            ORDER BY e.created_at DESC, e.id DESC
            LIMIT @limit";
        cmd.Parameters.AddWithValue("@kind", string.IsNullOrWhiteSpace(kind) ? DBNull.Value : kind);
        cmd.Parameters.AddWithValue("@search", string.IsNullOrWhiteSpace(search) ? DBNull.Value : $"%{search.Trim()}%");
        cmd.Parameters.AddWithValue("@limit", limit);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new AuditEvent
            {
                Id = reader.GetInt32(0),
                UserId = reader.IsDBNull(1) ? null : reader.GetInt32(1),
                UserName = reader.GetString(2),
                Kind = reader.GetString(3),
                Entity = reader.IsDBNull(4) ? "" : reader.GetString(4),
                EntityId = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                Detail = reader.IsDBNull(6) ? "" : reader.GetString(6),
                CreatedAt = reader.GetDateTime(7)
            });
        }
        return result;
    }
}
