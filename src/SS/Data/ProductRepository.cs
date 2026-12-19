using System;
using System.Collections.ObjectModel;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class ProductRepository
{
    private readonly string _connectionString;

    public ProductRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    private const string SelectSql = @"
        SELECT p.id, p.name, COALESCE(p.description, ''),
               COALESCE(p.barcode, ''), p.price, COALESCE(p.cost, 0), p.stock,
               COALESCE(p.min_stock, 0),
               COALESCE(p.category_id, 0),
               p.supplier_id, COALESCE(s.name, '')
        FROM products p
        LEFT JOIN suppliers s ON s.id = p.supplier_id";

    public ObservableCollection<Product> GetAll()
    {
        var result = new ObservableCollection<Product>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + " ORDER BY p.name";

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public void Add(Product product)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO products (name, description, barcode, price, cost, stock, category_id, min_stock, supplier_id)
            VALUES (@name, @description, @barcode, @price, @cost, @stock, @category_id, @min_stock, @supplier_id)";

        Bind(cmd, product);
        cmd.ExecuteNonQuery();
        product.Id = (int)cmd.LastInsertedId;

        if (product.Stock > 0)
        {
            using var movement = conn.CreateCommand();
            movement.CommandText = @"
                INSERT INTO stock_movements (product_id, kind, quantity, reference)
                VALUES (@id, 'entrada', @qty, 'Alta de producto')";
            movement.Parameters.AddWithValue("@id", product.Id);
            movement.Parameters.AddWithValue("@qty", product.Stock);
            movement.ExecuteNonQuery();
        }
    }

    public void Update(Product product)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE products
            SET name = @name, description = @description, barcode = @barcode, price = @price,
                cost = @cost, stock = @stock, category_id = @category_id, min_stock = @min_stock,
                supplier_id = @supplier_id
            WHERE id = @id";

        cmd.Parameters.AddWithValue("@id", product.Id);
        Bind(cmd, product);
        cmd.ExecuteNonQuery();
    }

    private static void Bind(MySqlCommand cmd, Product product)
    {
        cmd.Parameters.AddWithValue("@name", product.Name);
        cmd.Parameters.AddWithValue("@description", product.Description ?? "");
        cmd.Parameters.AddWithValue("@barcode", string.IsNullOrWhiteSpace(product.Barcode) ? DBNull.Value : product.Barcode);
        cmd.Parameters.AddWithValue("@price", product.Price);
        cmd.Parameters.AddWithValue("@cost", product.Cost);
        cmd.Parameters.AddWithValue("@stock", product.Stock);
        cmd.Parameters.AddWithValue("@category_id", product.CategoryId == 0 ? (object)DBNull.Value : product.CategoryId);
        cmd.Parameters.AddWithValue("@min_stock", product.MinStock);
        cmd.Parameters.AddWithValue("@supplier_id", product.SupplierId.HasValue ? (object)product.SupplierId.Value : DBNull.Value);
    }

    public bool Delete(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM sale_items WHERE product_id = @id";
            check.Parameters.AddWithValue("@id", id);
            if (Convert.ToInt64(check.ExecuteScalar()) > 0)
                throw new InvalidOperationException("No se puede eliminar un producto con ventas registradas.");
        }

        using (var movements = conn.CreateCommand())
        {
            movements.CommandText = "DELETE FROM stock_movements WHERE product_id = @id";
            movements.Parameters.AddWithValue("@id", id);
            movements.ExecuteNonQuery();
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM products WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public void DeleteAll()
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            DELETE p FROM products p
            WHERE NOT EXISTS (SELECT 1 FROM sale_items si WHERE si.product_id = p.id)";
        cmd.ExecuteNonQuery();
    }

    public Product? GetById(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + " WHERE p.id = @id";
        cmd.Parameters.AddWithValue("@id", id);

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public Product? GetByBarcode(string barcode)
    {
        if (string.IsNullOrWhiteSpace(barcode)) return null;

        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + " WHERE p.barcode = @barcode";
        cmd.Parameters.AddWithValue("@barcode", barcode);

        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public ObservableCollection<Product> GetLowStock()
    {
        var result = new ObservableCollection<Product>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = SelectSql + " WHERE p.stock <= p.min_stock ORDER BY p.stock";

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public ObservableCollection<StockMovement> GetMovements(int? productId = null, int limit = 200)
    {
        var result = new ObservableCollection<StockMovement>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT m.id, m.product_id, COALESCE(p.name, 'Producto eliminado'),
                   m.kind, m.quantity, COALESCE(m.reference, ''), m.created_at
            FROM stock_movements m
            LEFT JOIN products p ON p.id = m.product_id
            WHERE (@product_id IS NULL OR m.product_id = @product_id)
            ORDER BY m.created_at DESC, m.id DESC
            LIMIT @limit";
        cmd.Parameters.AddWithValue("@product_id", productId.HasValue ? (object)productId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@limit", limit);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new StockMovement
            {
                Id = reader.GetInt32(0),
                ProductId = reader.GetInt32(1),
                ProductName = reader.GetString(2),
                Kind = reader.GetString(3),
                Quantity = reader.GetInt32(4),
                Reference = reader.GetString(5),
                CreatedAt = reader.GetDateTime(6)
            });
        }
        return result;
    }

    private static Product Read(MySqlDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Name = reader.GetString(1),
        Description = reader.IsDBNull(2) ? "" : reader.GetString(2),
        Barcode = reader.IsDBNull(3) ? "" : reader.GetString(3),
        Price = reader.GetDecimal(4),
        Cost = reader.GetDecimal(5),
        Stock = reader.GetInt32(6),
        MinStock = reader.IsDBNull(7) ? 0 : reader.GetInt32(7),
        CategoryId = reader.IsDBNull(8) ? 0 : reader.GetInt32(8),
        SupplierId = reader.IsDBNull(9) ? null : reader.GetInt32(9),
        SupplierName = reader.IsDBNull(10) ? "" : reader.GetString(10)
    };
}
