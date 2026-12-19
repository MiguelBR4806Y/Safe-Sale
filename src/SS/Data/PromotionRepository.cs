using System;
using System.Collections.ObjectModel;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class PromotionRepository
{
    private readonly string _connectionString;

    public PromotionRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    private const string SelectSql = @"
        SELECT p.id, p.name, p.kind, p.value, p.product_id, p.category_id,
               p.active, p.start_date, p.end_date,
               CASE
                   WHEN p.product_id IS NOT NULL THEN COALESCE(pr.name, 'Producto eliminado')
                   WHEN p.category_id IS NOT NULL THEN COALESCE(c.name, 'Categoría eliminada')
                   ELSE 'Todo el inventario'
               END AS target_name
        FROM promotions p
        LEFT JOIN products pr ON pr.id = p.product_id
        LEFT JOIN categories c ON c.id = p.category_id";

    public ObservableCollection<Promotion> GetAll()
    {
        var result = new ObservableCollection<Promotion>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + " ORDER BY p.active DESC, p.id DESC";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public ObservableCollection<Promotion> GetActiveForSales()
    {
        var result = new ObservableCollection<Promotion>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + @"
            WHERE p.active = 1
              AND (p.start_date IS NULL OR p.start_date <= CURDATE())
              AND (p.end_date IS NULL OR p.end_date >= CURDATE())
            ORDER BY p.id";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public void Add(Promotion promotion)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO promotions (name, kind, value, product_id, category_id, active, start_date, end_date)
            VALUES (@name, @kind, @value, @product_id, @category_id, @active, @start_date, @end_date)";
        Bind(cmd, promotion);
        cmd.ExecuteNonQuery();
        AuditRepository.Log(conn, null, null, "promocion_creada", "promocion", null, $"Promoción {promotion.Name}");
    }

    public void Update(Promotion promotion)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE promotions
            SET name = @name, kind = @kind, value = @value, product_id = @product_id,
                category_id = @category_id, active = @active, start_date = @start_date, end_date = @end_date
            WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", promotion.Id);
        Bind(cmd, promotion);
        cmd.ExecuteNonQuery();
    }

    public void Delete(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM promotions WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    private static void Bind(MySqlCommand cmd, Promotion p)
    {
        cmd.Parameters.AddWithValue("@name", p.Name);
        cmd.Parameters.AddWithValue("@kind", p.Kind);
        cmd.Parameters.AddWithValue("@value", p.Value);
        cmd.Parameters.AddWithValue("@product_id", p.ProductId.HasValue ? (object)p.ProductId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@category_id", p.CategoryId.HasValue ? (object)p.CategoryId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@active", p.Active ? 1 : 0);
        cmd.Parameters.AddWithValue("@start_date", p.StartDate.HasValue ? (object)p.StartDate.Value.Date : DBNull.Value);
        cmd.Parameters.AddWithValue("@end_date", p.EndDate.HasValue ? (object)p.EndDate.Value.Date : DBNull.Value);
    }

    private static Promotion Read(MySqlDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Name = r.GetString(1),
        Kind = r.GetString(2),
        Value = r.GetDecimal(3),
        ProductId = r.IsDBNull(4) ? null : r.GetInt32(4),
        CategoryId = r.IsDBNull(5) ? null : r.GetInt32(5),
        Active = r.GetBoolean(6),
        StartDate = r.IsDBNull(7) ? null : r.GetDateTime(7),
        EndDate = r.IsDBNull(8) ? null : r.GetDateTime(8),
        TargetName = r.IsDBNull(9) ? "Todo el inventario" : r.GetString(9)
    };
}
