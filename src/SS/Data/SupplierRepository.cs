using System;
using System.Collections.ObjectModel;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class SupplierRepository
{
    private readonly string _connectionString;

    public SupplierRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public ObservableCollection<Supplier> GetAll()
    {
        var result = new ObservableCollection<Supplier>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT id, name, contact, email, phone, active, created_at
            FROM suppliers ORDER BY active DESC, name";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new Supplier
            {
                Id = reader.GetInt32(0),
                Name = reader.GetString(1),
                Contact = reader.IsDBNull(2) ? "" : reader.GetString(2),
                Email = reader.IsDBNull(3) ? "" : reader.GetString(3),
                Phone = reader.IsDBNull(4) ? "" : reader.GetString(4),
                Active = reader.GetBoolean(5),
                CreatedAt = reader.GetDateTime(6)
            });
        }
        return result;
    }

    public int Add(Supplier s)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO suppliers (name, contact, email, phone, active)
            VALUES (@name, @contact, @email, @phone, @active)";
        cmd.Parameters.AddWithValue("@name", s.Name);
        cmd.Parameters.AddWithValue("@contact", s.Contact ?? "");
        cmd.Parameters.AddWithValue("@email", s.Email ?? "");
        cmd.Parameters.AddWithValue("@phone", s.Phone ?? "");
        cmd.Parameters.AddWithValue("@active", s.Active ? 1 : 0);
        cmd.ExecuteNonQuery();
        s.Id = (int)cmd.LastInsertedId;
        AuditRepository.Log(conn, null, null, "proveedor_creado", "proveedor", s.Id, $"Proveedor {s.Name}");
        return s.Id;
    }

    public void Update(Supplier s)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE suppliers
            SET name = @name, contact = @contact, email = @email, phone = @phone, active = @active
            WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", s.Id);
        cmd.Parameters.AddWithValue("@name", s.Name);
        cmd.Parameters.AddWithValue("@contact", s.Contact ?? "");
        cmd.Parameters.AddWithValue("@email", s.Email ?? "");
        cmd.Parameters.AddWithValue("@phone", s.Phone ?? "");
        cmd.Parameters.AddWithValue("@active", s.Active ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    public void Delete(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM purchases WHERE supplier_id = @id";
            check.Parameters.AddWithValue("@id", id);
            if (Convert.ToInt64(check.ExecuteScalar()) > 0)
            {
                using var deactivate = conn.CreateCommand();
                deactivate.CommandText = "UPDATE suppliers SET active = 0 WHERE id = @id";
                deactivate.Parameters.AddWithValue("@id", id);
                deactivate.ExecuteNonQuery();
                return;
            }
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM suppliers WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public Supplier? GetById(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, contact, email, phone, active, created_at FROM suppliers WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return null;
        return new Supplier
        {
            Id = reader.GetInt32(0),
            Name = reader.GetString(1),
            Contact = reader.IsDBNull(2) ? "" : reader.GetString(2),
            Email = reader.IsDBNull(3) ? "" : reader.GetString(3),
            Phone = reader.IsDBNull(4) ? "" : reader.GetString(4),
            Active = reader.GetBoolean(5),
            CreatedAt = reader.GetDateTime(6)
        };
    }
}
