using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class PurchaseRepository
{
    private readonly string _connectionString;

    public PurchaseRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public sealed record PurchaseLine(int ProductId, int Quantity, decimal UnitCost);

    public int RegisterPurchase(int? supplierId, int? userId, IReadOnlyCollection<PurchaseLine> lines)
    {
        if (lines == null || lines.Count == 0)
            throw new InvalidOperationException("La compra debe tener al menos un producto.");

        var grouped = lines
            .Where(l => l.Quantity > 0)
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Quantity = g.Sum(x => x.Quantity),
                UnitCost = g.Sum(x => x.Quantity * x.UnitCost) / g.Sum(x => x.Quantity)
            })
            .OrderBy(x => x.ProductId)
            .ToList();

        if (grouped.Count == 0)
            throw new InvalidOperationException("La compra debe tener cantidades mayores a 0.");

        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            var total = grouped.Sum(g => Math.Round(g.Quantity * g.UnitCost, 2, MidpointRounding.AwayFromZero));

            int purchaseId;
            using (var insert = conn.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText = @"
                    INSERT INTO purchases (supplier_id, user_id, total, status, created_at)
                    VALUES (@supplier_id, @user_id, @total, 'completada', NOW())";
                insert.Parameters.AddWithValue("@supplier_id", supplierId.HasValue ? (object)supplierId.Value : DBNull.Value);
                insert.Parameters.AddWithValue("@user_id", userId.HasValue ? (object)userId.Value : DBNull.Value);
                insert.Parameters.AddWithValue("@total", total);
                insert.ExecuteNonQuery();
                purchaseId = (int)insert.LastInsertedId;
            }

            foreach (var item in grouped)
            {
                int stock;
                decimal currentCost;
                string name;

                using (var select = conn.CreateCommand())
                {
                    select.Transaction = tx;
                    select.CommandText = "SELECT name, stock, cost FROM products WHERE id = @id FOR UPDATE";
                    select.Parameters.AddWithValue("@id", item.ProductId);
                    using var reader = select.ExecuteReader();
                    if (!reader.Read())
                        throw new InvalidOperationException($"Producto {item.ProductId} no encontrado.");
                    name = reader.GetString(0);
                    stock = reader.GetInt32(1);
                    currentCost = reader.IsDBNull(2) ? 0m : reader.GetDecimal(2);
                }

                var newStock = stock + item.Quantity;
                var unitCost = Math.Round(item.UnitCost, 2, MidpointRounding.AwayFromZero);
                var newCost = newStock > 0
                    ? Math.Round((currentCost * stock + unitCost * item.Quantity) / newStock, 2, MidpointRounding.AwayFromZero)
                    : unitCost;

                using (var update = conn.CreateCommand())
                {
                    update.Transaction = tx;
                    update.CommandText = "UPDATE products SET stock = @stock, cost = @cost WHERE id = @id";
                    update.Parameters.AddWithValue("@stock", newStock);
                    update.Parameters.AddWithValue("@cost", newCost);
                    update.Parameters.AddWithValue("@id", item.ProductId);
                    update.ExecuteNonQuery();
                }

                using (var lineInsert = conn.CreateCommand())
                {
                    lineInsert.Transaction = tx;
                    lineInsert.CommandText = @"
                        INSERT INTO purchase_items (purchase_id, product_id, quantity, unit_cost)
                        VALUES (@purchase_id, @product_id, @quantity, @unit_cost)";
                    lineInsert.Parameters.AddWithValue("@purchase_id", purchaseId);
                    lineInsert.Parameters.AddWithValue("@product_id", item.ProductId);
                    lineInsert.Parameters.AddWithValue("@quantity", item.Quantity);
                    lineInsert.Parameters.AddWithValue("@unit_cost", unitCost);
                    lineInsert.ExecuteNonQuery();
                }

                using (var movement = conn.CreateCommand())
                {
                    movement.Transaction = tx;
                    movement.CommandText = @"
                        INSERT INTO stock_movements (product_id, kind, quantity, reference)
                        VALUES (@product_id, 'compra', @quantity, @reference)";
                    movement.Parameters.AddWithValue("@product_id", item.ProductId);
                    movement.Parameters.AddWithValue("@quantity", item.Quantity);
                    movement.Parameters.AddWithValue("@reference", $"Compra #{purchaseId}");
                    movement.ExecuteNonQuery();
                }
            }

            using (var expense = conn.CreateCommand())
            {
                expense.Transaction = tx;
                expense.CommandText = @"
                    INSERT INTO expenses (category, description, amount, expense_date, purchase_id)
                    VALUES ('compra', @description, @amount, NOW(), @purchase_id)";
                expense.Parameters.AddWithValue("@description", $"Compra #{purchaseId} ({grouped.Count} productos)");
                expense.Parameters.AddWithValue("@amount", total);
                expense.Parameters.AddWithValue("@purchase_id", purchaseId);
                expense.ExecuteNonQuery();
            }

            AuditRepository.Log(conn, tx, userId, "compra_registrada", "compra", purchaseId,
                $"Compra #{purchaseId} por ${total:F2}");

            tx.Commit();
            return purchaseId;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public void Annul(int purchaseId, int? userId = null)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            string status;
            using (var select = conn.CreateCommand())
            {
                select.Transaction = tx;
                select.CommandText = "SELECT status FROM purchases WHERE id = @id FOR UPDATE";
                select.Parameters.AddWithValue("@id", purchaseId);
                var value = select.ExecuteScalar();
                if (value == null || value == DBNull.Value)
                    throw new InvalidOperationException("La compra no existe.");
                status = Convert.ToString(value) ?? "";
            }

            if (string.Equals(status, "anulada", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La compra ya fue anulada.");

            var items = new List<(int ProductId, int Quantity)>();
            using (var itemCmd = conn.CreateCommand())
            {
                itemCmd.Transaction = tx;
                itemCmd.CommandText = "SELECT product_id, quantity FROM purchase_items WHERE purchase_id = @id";
                itemCmd.Parameters.AddWithValue("@id", purchaseId);
                using var reader = itemCmd.ExecuteReader();
                while (reader.Read())
                    items.Add((reader.GetInt32(0), reader.GetInt32(1)));
            }

            foreach (var (productId, quantity) in items)
            {
                using (var check = conn.CreateCommand())
                {
                    check.Transaction = tx;
                    check.CommandText = "SELECT stock FROM products WHERE id = @id FOR UPDATE";
                    check.Parameters.AddWithValue("@id", productId);
                    var stock = Convert.ToInt32(check.ExecuteScalar() ?? 0);
                    if (stock < quantity)
                        throw new InvalidOperationException(
                            "No se puede anular la compra: parte de la mercancía ya se vendió.");
                }

                using (var update = conn.CreateCommand())
                {
                    update.Transaction = tx;
                    update.CommandText = "UPDATE products SET stock = stock - @qty WHERE id = @id";
                    update.Parameters.AddWithValue("@qty", quantity);
                    update.Parameters.AddWithValue("@id", productId);
                    update.ExecuteNonQuery();
                }

                using (var movement = conn.CreateCommand())
                {
                    movement.Transaction = tx;
                    movement.CommandText = @"
                        INSERT INTO stock_movements (product_id, kind, quantity, reference)
                        VALUES (@product_id, 'anulacion_compra', @quantity, @reference)";
                    movement.Parameters.AddWithValue("@product_id", productId);
                    movement.Parameters.AddWithValue("@quantity", -quantity);
                    movement.Parameters.AddWithValue("@reference", $"Anulación compra #{purchaseId}");
                    movement.ExecuteNonQuery();
                }
            }

            using (var expense = conn.CreateCommand())
            {
                expense.Transaction = tx;
                expense.CommandText = "DELETE FROM expenses WHERE purchase_id = @id";
                expense.Parameters.AddWithValue("@id", purchaseId);
                expense.ExecuteNonQuery();
            }

            using (var update = conn.CreateCommand())
            {
                update.Transaction = tx;
                update.CommandText = "UPDATE purchases SET status = 'anulada', annulled_at = NOW() WHERE id = @id";
                update.Parameters.AddWithValue("@id", purchaseId);
                update.ExecuteNonQuery();
            }

            AuditRepository.Log(conn, tx, userId, "compra_anulada", "compra", purchaseId,
                $"Compra #{purchaseId} anulada");
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public ObservableCollection<Purchase> GetAll()
    {
        var result = new ObservableCollection<Purchase>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT p.id, p.supplier_id, COALESCE(s.name, ''), COALESCE(u.username, 'Sistema'),
                   p.total, p.status, p.created_at, p.annulled_at,
                   (SELECT COUNT(*) FROM purchase_items pi WHERE pi.purchase_id = p.id)
            FROM purchases p
            LEFT JOIN suppliers s ON s.id = p.supplier_id
            LEFT JOIN users u ON u.id = p.user_id
            ORDER BY p.created_at DESC, p.id DESC";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new Purchase
            {
                Id = reader.GetInt32(0),
                SupplierId = reader.IsDBNull(1) ? null : reader.GetInt32(1),
                SupplierName = reader.IsDBNull(2) ? "" : reader.GetString(2),
                UserName = reader.GetString(3),
                Total = reader.GetDecimal(4),
                Status = reader.IsDBNull(5) ? "completada" : reader.GetString(5),
                CreatedAt = reader.GetDateTime(6),
                AnnulledAt = reader.IsDBNull(7) ? null : reader.GetDateTime(7),
                ItemCount = Convert.ToInt32(reader.GetInt64(8))
            });
        }
        return result;
    }

    public ObservableCollection<PurchaseItem> GetItems(int purchaseId)
    {
        var result = new ObservableCollection<PurchaseItem>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT pi.id, pi.purchase_id, pi.product_id, COALESCE(p.name, 'Producto eliminado'),
                   pi.quantity, pi.unit_cost
            FROM purchase_items pi
            LEFT JOIN products p ON p.id = pi.product_id
            WHERE pi.purchase_id = @id
            ORDER BY pi.id";
        cmd.Parameters.AddWithValue("@id", purchaseId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new PurchaseItem
            {
                Id = reader.GetInt32(0),
                PurchaseId = reader.GetInt32(1),
                ProductId = reader.GetInt32(2),
                ProductName = reader.GetString(3),
                Quantity = reader.GetInt32(4),
                UnitCost = reader.GetDecimal(5)
            });
        }
        return result;
    }
}
