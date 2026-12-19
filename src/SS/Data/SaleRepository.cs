using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using MySqlConnector;
using SS.Models;
using SS.Services;

namespace SS.Data;

public class SaleRepository
{
    private readonly string _connectionString;

    public SaleRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public sealed record SaleLine(int ProductId, int Quantity, decimal Price);

    public sealed record SaleRequest(
        int? UserId,
        int CashSessionId,
        string PaymentMethod,
        decimal IvaRate,
        IReadOnlyCollection<SaleLine> Items,
        int? ClientId = null,
        decimal ManualDiscount = 0m,
        decimal? CashReceived = null,
        string? IdempotencyKey = null);

    public sealed record SaleResult(
        int SaleId,
        decimal GrossSubtotal,
        decimal Discount,
        decimal Subtotal,
        decimal IvaRate,
        decimal IvaAmount,
        decimal Total,
        decimal Change,
        decimal CostTotal,
        string PromotionSummary);

    public sealed class PaymentMethodSummary
    {
        public string Method { get; set; } = "";
        public int Count { get; set; }
        public decimal Total { get; set; }
        public string TotalLabel => $"${Total:F2}";
    }

    private const string SaleSelect = @"
        SELECT s.id, s.user_id, COALESCE(u.username, 'Sistema'),
               s.subtotal, s.iva_rate, s.iva_amount, s.total, s.payment_method, s.created_at,
               (SELECT COUNT(*) FROM sale_items si WHERE si.sale_id = s.id),
               (SELECT COALESCE(SUM(si.quantity), 0) FROM sale_items si WHERE si.sale_id = s.id),
               s.discount, s.total_cost, s.estado, s.client_id, COALESCE(c.name, ''),
               s.cash_received, s.change_amount, s.anulada_en, s.motivo_anulacion
        FROM sales s
        LEFT JOIN users u ON u.id = s.user_id
        LEFT JOIN clients c ON c.id = s.client_id";

    public SaleResult RegisterSale(SaleRequest request)
    {
        var paymentMethod = string.IsNullOrWhiteSpace(request.PaymentMethod) ? "Efectivo" : request.PaymentMethod;

        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
            {
                using var check = conn.CreateCommand();
                check.Transaction = tx;
                check.CommandText = @"
                    SELECT id, subtotal, discount, iva_rate, iva_amount, total, estado
                    FROM sales
                    WHERE user_id = @user_id AND idempotency_key = @key
                    LIMIT 1 FOR UPDATE";
                check.Parameters.AddWithValue("@user_id", request.UserId.HasValue ? (object)request.UserId.Value : DBNull.Value);
                check.Parameters.AddWithValue("@key", request.IdempotencyKey);
                using var reader = check.ExecuteReader();
                if (reader.Read())
                {
                    var existingId = reader.GetInt32(0);
                    var estado = reader.GetString(6);
                    var subtotal = reader.GetDecimal(1);
                    var discount = reader.GetDecimal(2);
                    var ivaRate = reader.GetDecimal(3);
                    var ivaAmount = reader.GetDecimal(4);
                    var total = reader.GetDecimal(5);
                    reader.Close();
                    if (string.Equals(estado, "anulada", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("La venta original fue anulada; no se puede reintentar el cobro.");
                    tx.Commit();
                    return new SaleResult(existingId, subtotal + discount, discount, subtotal, ivaRate, ivaAmount, total, 0, 0, "");
                }
                reader.Close();
            }

            decimal openingAmount;
            using (var cashCmd = conn.CreateCommand())
            {
                cashCmd.Transaction = tx;
                cashCmd.CommandText = @"
                    SELECT user_id, opening_amount, closed_at
                    FROM cash_sessions WHERE id = @id FOR UPDATE";
                cashCmd.Parameters.AddWithValue("@id", request.CashSessionId);
                using var reader = cashCmd.ExecuteReader();
                if (!reader.Read())
                    throw new InvalidOperationException("La caja no existe.");
                if (!reader.IsDBNull(2))
                    throw new InvalidOperationException("La caja está cerrada.");
                var sessionUserId = reader.GetInt32(0);
                if (request.UserId.HasValue && sessionUserId != request.UserId.Value)
                    throw new InvalidOperationException("La caja no pertenece al usuario.");
                openingAmount = reader.GetDecimal(1);
            }

            var grouped = request.Items
                .Where(i => i.Quantity > 0)
                .GroupBy(i => i.ProductId)
                .Select(g => new { ProductId = g.Key, Quantity = g.Sum(x => x.Quantity) })
                .OrderBy(x => x.ProductId)
                .ToList();

            if (grouped.Count == 0)
                throw new InvalidOperationException("La venta no tiene items.");

            var lineInputs = new List<SaleLineInput>();
            foreach (var item in grouped)
            {
                using var prodCmd = conn.CreateCommand();
                prodCmd.Transaction = tx;
                prodCmd.CommandText = @"
                    SELECT id, name, category_id, price, cost, stock
                    FROM products WHERE id = @id FOR UPDATE";
                prodCmd.Parameters.AddWithValue("@id", item.ProductId);
                using var reader = prodCmd.ExecuteReader();
                if (!reader.Read())
                    throw new InvalidOperationException($"Producto {item.ProductId} no encontrado.");
                var stock = reader.GetInt32(5);
                if (stock < item.Quantity)
                {
                    var name = reader.GetString(1);
                    throw new InvalidOperationException($"Stock insuficiente para {name} (disponible: {stock}).");
                }

                lineInputs.Add(new SaleLineInput
                {
                    ProductId = reader.GetInt32(0),
                    Name = reader.GetString(1),
                    CategoryId = reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
                    UnitPrice = reader.GetDecimal(3),
                    Cost = reader.GetDecimal(4),
                    Quantity = item.Quantity,
                    Stock = stock
                });
            }

            var promos = new List<PromotionRule>();
            using (var promoCmd = conn.CreateCommand())
            {
                promoCmd.Transaction = tx;
                promoCmd.CommandText = @"
                    SELECT id, name, kind, value, product_id, category_id
                    FROM promotions
                    WHERE active = 1
                      AND (start_date IS NULL OR start_date <= CURDATE())
                      AND (end_date IS NULL OR end_date >= CURDATE())
                    ORDER BY id";
                using var reader = promoCmd.ExecuteReader();
                while (reader.Read())
                {
                    promos.Add(new PromotionRule
                    {
                        Id = reader.GetInt32(0),
                        Name = reader.GetString(1),
                        Kind = reader.GetString(2),
                        Value = reader.GetDecimal(3),
                        ProductId = reader.IsDBNull(4) ? null : reader.GetInt32(4),
                        CategoryId = reader.IsDBNull(5) ? null : reader.GetInt32(5)
                    });
                }
            }

            var calc = SaleCalculator.Compute(lineInputs, promos, request.ManualDiscount, request.IvaRate);

            if (calc.Subtotal <= 0m)
                throw new InvalidOperationException("El total de la venta debe ser mayor a 0.");

            decimal? cashReceived = null;
            decimal? changeAmount = null;
            if (paymentMethod == "Efectivo" && request.CashReceived.HasValue)
            {
                if (request.CashReceived.Value < calc.Total)
                    throw new InvalidOperationException(
                        $"El efectivo recibido (${request.CashReceived.Value:F2}) no alcanza para cubrir el total (${calc.Total:F2}).");
                cashReceived = request.CashReceived.Value;
                changeAmount = request.CashReceived.Value - calc.Total;
            }

            if (paymentMethod == "Crédito")
            {
                if (!request.ClientId.HasValue)
                    throw new InvalidOperationException("Para vender al crédito debe seleccionar un cliente.");

                using var clientCmd = conn.CreateCommand();
                clientCmd.Transaction = tx;
                clientCmd.CommandText = @"
                    SELECT credit_limit, credit_used FROM clients WHERE id = @id FOR UPDATE";
                clientCmd.Parameters.AddWithValue("@id", request.ClientId.Value);
                using var reader = clientCmd.ExecuteReader();
                if (!reader.Read())
                    throw new InvalidOperationException("Cliente no encontrado.");
                var limit = reader.GetDecimal(0);
                var used = reader.GetDecimal(1);
                reader.Close();

                if (limit - used < calc.Total)
                    throw new InvalidOperationException(
                        $"Crédito insuficiente. Disponible: ${limit - used:F2}, total: ${calc.Total:F2}.");

                using var creditUpdate = conn.CreateCommand();
                creditUpdate.Transaction = tx;
                creditUpdate.CommandText = "UPDATE clients SET credit_used = credit_used + @amount WHERE id = @id";
                creditUpdate.Parameters.AddWithValue("@amount", calc.Total);
                creditUpdate.Parameters.AddWithValue("@id", request.ClientId.Value);
                creditUpdate.ExecuteNonQuery();
            }

            int saleId;
            using (var insert = conn.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText = @"
                    INSERT INTO sales
                        (user_id, cash_session_id, client_id, subtotal, discount, iva_rate, iva_amount,
                         total, total_cost, payment_method, estado, cash_received, change_amount,
                         idempotency_key, created_at)
                    VALUES
                        (@user_id, @cash_session_id, @client_id, @subtotal, @discount, @iva_rate, @iva_amount,
                         @total, @total_cost, @payment_method, 'completada', @cash_received, @change_amount,
                         @idempotency_key, NOW())";
                insert.Parameters.AddWithValue("@user_id", request.UserId.HasValue ? (object)request.UserId.Value : DBNull.Value);
                insert.Parameters.AddWithValue("@cash_session_id", request.CashSessionId);
                insert.Parameters.AddWithValue("@client_id", request.ClientId.HasValue ? (object)request.ClientId.Value : DBNull.Value);
                insert.Parameters.AddWithValue("@subtotal", calc.Subtotal);
                insert.Parameters.AddWithValue("@discount", calc.Discount);
                insert.Parameters.AddWithValue("@iva_rate", request.IvaRate);
                insert.Parameters.AddWithValue("@iva_amount", calc.IvaAmount);
                insert.Parameters.AddWithValue("@total", calc.Total);
                insert.Parameters.AddWithValue("@total_cost", calc.CostTotal);
                insert.Parameters.AddWithValue("@payment_method", paymentMethod);
                insert.Parameters.AddWithValue("@cash_received", cashReceived.HasValue ? (object)cashReceived.Value : DBNull.Value);
                insert.Parameters.AddWithValue("@change_amount", changeAmount.HasValue ? (object)changeAmount.Value : DBNull.Value);
                insert.Parameters.AddWithValue("@idempotency_key", string.IsNullOrWhiteSpace(request.IdempotencyKey) ? DBNull.Value : request.IdempotencyKey);
                insert.ExecuteNonQuery();
                saleId = (int)insert.LastInsertedId;
            }

            foreach (var line in calc.Lines)
            {
                using (var itemInsert = conn.CreateCommand())
                {
                    itemInsert.Transaction = tx;
                    itemInsert.CommandText = @"
                        INSERT INTO sale_items (sale_id, product_id, quantity, price_sold, cost_unit, discount_share)
                        VALUES (@sale_id, @product_id, @quantity, @price, @cost, @discount)";
                    itemInsert.Parameters.AddWithValue("@sale_id", saleId);
                    itemInsert.Parameters.AddWithValue("@product_id", line.ProductId);
                    itemInsert.Parameters.AddWithValue("@quantity", line.Quantity);
                    itemInsert.Parameters.AddWithValue("@price", line.UnitPrice);
                    itemInsert.Parameters.AddWithValue("@cost", line.Cost);
                    itemInsert.Parameters.AddWithValue("@discount", line.Discount);
                    itemInsert.ExecuteNonQuery();
                }

                using (var stockUpdate = conn.CreateCommand())
                {
                    stockUpdate.Transaction = tx;
                    stockUpdate.CommandText = @"
                        UPDATE products SET stock = stock - @qty
                        WHERE id = @id AND stock >= @qty";
                    stockUpdate.Parameters.AddWithValue("@qty", line.Quantity);
                    stockUpdate.Parameters.AddWithValue("@id", line.ProductId);
                    if (stockUpdate.ExecuteNonQuery() != 1)
                        throw new InvalidOperationException($"Stock insuficiente para {line.Name}.");
                }

                using (var movement = conn.CreateCommand())
                {
                    movement.Transaction = tx;
                    movement.CommandText = @"
                        INSERT INTO stock_movements (product_id, kind, quantity, reference)
                        VALUES (@product_id, 'venta', @quantity, @reference)";
                    movement.Parameters.AddWithValue("@product_id", line.ProductId);
                    movement.Parameters.AddWithValue("@quantity", line.Quantity);
                    movement.Parameters.AddWithValue("@reference", $"Venta #{saleId}");
                    movement.ExecuteNonQuery();
                }
            }

            using (var cash = conn.CreateCommand())
            {
                cash.Transaction = tx;
                cash.CommandText = @"
                    UPDATE cash_sessions
                    SET cash_sales = cash_sales + @cash_part,
                        total_sales = total_sales + @total
                    WHERE id = @id";
                cash.Parameters.AddWithValue("@cash_part", paymentMethod == "Efectivo" ? calc.Total : 0m);
                cash.Parameters.AddWithValue("@total", calc.Total);
                cash.Parameters.AddWithValue("@id", request.CashSessionId);
                cash.ExecuteNonQuery();
            }

            using (var expected = conn.CreateCommand())
            {
                expected.Transaction = tx;
                expected.CommandText = "UPDATE cash_sessions SET expected_cash = opening_amount + cash_sales WHERE id = @id";
                expected.Parameters.AddWithValue("@id", request.CashSessionId);
                expected.ExecuteNonQuery();
            }

            AuditRepository.Log(conn, tx, request.UserId, "venta_creada", "venta", saleId,
                $"Venta #{saleId} por ${calc.Total:F2} ({paymentMethod})");

            tx.Commit();

            return new SaleResult(
                saleId,
                calc.GrossSubtotal,
                calc.Discount,
                calc.Subtotal,
                request.IvaRate,
                calc.IvaAmount,
                calc.Total,
                changeAmount ?? 0m,
                calc.CostTotal,
                calc.PromotionSummary);
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public void AnnulSale(int saleId, int? userId, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("Debe indicar el motivo de anulación.");

        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            int? cashSessionId;
            int? clientId;
            decimal total;
            decimal cashPart;
            string paymentMethod;
            string estado;

            using (var select = conn.CreateCommand())
            {
                select.Transaction = tx;
                select.CommandText = @"
                    SELECT cash_session_id, client_id, total, payment_method, estado
                    FROM sales WHERE id = @id FOR UPDATE";
                select.Parameters.AddWithValue("@id", saleId);
                using var reader = select.ExecuteReader();
                if (!reader.Read())
                    throw new InvalidOperationException("La venta no existe.");
                cashSessionId = reader.IsDBNull(0) ? null : reader.GetInt32(0);
                clientId = reader.IsDBNull(1) ? null : reader.GetInt32(1);
                total = reader.GetDecimal(2);
                paymentMethod = reader.IsDBNull(3) ? "" : reader.GetString(3);
                estado = reader.GetString(4);
            }

            if (string.Equals(estado, "anulada", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("La venta ya fue anulada.");

            cashPart = paymentMethod == "Efectivo" ? total : 0m;

            using (var items = conn.CreateCommand())
            {
                items.Transaction = tx;
                items.CommandText = "SELECT product_id, quantity FROM sale_items WHERE sale_id = @id";
                items.Parameters.AddWithValue("@id", saleId);
                var lines = new List<(int ProductId, int Quantity)>();
                using (var reader = items.ExecuteReader())
                {
                    while (reader.Read())
                        lines.Add((reader.GetInt32(0), reader.GetInt32(1)));
                }

                foreach (var (productId, quantity) in lines)
                {
                    using (var restore = conn.CreateCommand())
                    {
                        restore.Transaction = tx;
                        restore.CommandText = "UPDATE products SET stock = stock + @qty WHERE id = @id";
                        restore.Parameters.AddWithValue("@qty", quantity);
                        restore.Parameters.AddWithValue("@id", productId);
                        restore.ExecuteNonQuery();
                    }

                    using (var movement = conn.CreateCommand())
                    {
                        movement.Transaction = tx;
                        movement.CommandText = @"
                            INSERT INTO stock_movements (product_id, kind, quantity, reference)
                            VALUES (@product_id, 'anulacion', @quantity, @reference)";
                        movement.Parameters.AddWithValue("@product_id", productId);
                        movement.Parameters.AddWithValue("@quantity", quantity);
                        movement.Parameters.AddWithValue("@reference", $"Anulación venta #{saleId}");
                        movement.ExecuteNonQuery();
                    }
                }
            }

            if (paymentMethod == "Crédito" && clientId.HasValue)
            {
                using var credit = conn.CreateCommand();
                credit.Transaction = tx;
                credit.CommandText = @"
                    UPDATE clients SET credit_used = GREATEST(credit_used - @amount, 0)
                    WHERE id = @id";
                credit.Parameters.AddWithValue("@amount", total);
                credit.Parameters.AddWithValue("@id", clientId.Value);
                credit.ExecuteNonQuery();
            }

            if (cashSessionId.HasValue)
            {
                using (var cash = conn.CreateCommand())
                {
                    cash.Transaction = tx;
                    cash.CommandText = @"
                        UPDATE cash_sessions
                        SET total_sales = GREATEST(total_sales - @total, 0),
                            cash_sales = GREATEST(cash_sales - @cash_part, 0)
                        WHERE id = @id";
                    cash.Parameters.AddWithValue("@total", total);
                    cash.Parameters.AddWithValue("@cash_part", cashPart);
                    cash.Parameters.AddWithValue("@id", cashSessionId.Value);
                    cash.ExecuteNonQuery();
                }

                using (var expected = conn.CreateCommand())
                {
                    expected.Transaction = tx;
                    expected.CommandText = "UPDATE cash_sessions SET expected_cash = opening_amount + cash_sales WHERE id = @id";
                    expected.Parameters.AddWithValue("@id", cashSessionId.Value);
                    expected.ExecuteNonQuery();
                }
            }

            using (var update = conn.CreateCommand())
            {
                update.Transaction = tx;
                update.CommandText = @"
                    UPDATE sales
                    SET estado = 'anulada', anulada_en = NOW(), anulada_por = @user,
                        motivo_anulacion = @reason
                    WHERE id = @id";
                update.Parameters.AddWithValue("@user", userId.HasValue ? (object)userId.Value : DBNull.Value);
                update.Parameters.AddWithValue("@reason", reason.Trim());
                update.Parameters.AddWithValue("@id", saleId);
                update.ExecuteNonQuery();
            }

            AuditRepository.Log(conn, tx, userId, "venta_anulada", "venta", saleId,
                $"Venta #{saleId} anulada. Motivo: {reason.Trim()}");

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public ObservableCollection<SaleItem> GetItems(int saleId)
    {
        var result = new ObservableCollection<SaleItem>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT si.id, si.sale_id, si.product_id, COALESCE(p.name, 'Producto eliminado'),
                   si.quantity, si.price_sold, si.cost_unit, si.discount_share
            FROM sale_items si
            LEFT JOIN products p ON p.id = si.product_id
            WHERE si.sale_id = @sale_id
            ORDER BY si.id";
        cmd.Parameters.AddWithValue("@sale_id", saleId);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new SaleItem
            {
                Id = reader.GetInt32(0),
                SaleId = reader.GetInt32(1),
                ProductId = reader.GetInt32(2),
                ProductName = reader.GetString(3),
                Quantity = reader.GetInt32(4),
                PriceSold = reader.GetDecimal(5),
                CostUnit = reader.GetDecimal(6),
                DiscountShare = reader.GetDecimal(7)
            });
        }
        return result;
    }

    public Sale? GetById(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = SaleSelect + " WHERE s.id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadSale(reader) : null;
    }

    public ObservableCollection<Sale> GetAll()
    {
        var result = new ObservableCollection<Sale>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = SaleSelect + " ORDER BY s.created_at DESC, s.id DESC";

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(ReadSale(reader));
        return result;
    }

    public ObservableCollection<Sale> GetByDateRange(DateTime from, DateTime to)
    {
        var result = new ObservableCollection<Sale>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = SaleSelect + @"
            WHERE s.created_at BETWEEN @from AND @to
            ORDER BY s.created_at DESC, s.id DESC";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(ReadSale(reader));
        return result;
    }

    private static Sale ReadSale(MySqlDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        UserId = reader.IsDBNull(1) ? 0 : reader.GetInt32(1),
        UserName = reader.IsDBNull(2) ? "Sistema" : reader.GetString(2),
        Subtotal = reader.GetDecimal(3),
        IvaRate = reader.GetDecimal(4),
        IvaAmount = reader.GetDecimal(5),
        Total = reader.GetDecimal(6),
        PaymentMethod = reader.IsDBNull(7) ? "" : reader.GetString(7),
        CreatedAt = reader.GetDateTime(8),
        LineCount = Convert.ToInt32(reader.GetInt64(9)),
        UnitsCount = Convert.ToInt32(reader.GetDecimal(10)),
        Discount = reader.GetDecimal(11),
        TotalCost = reader.GetDecimal(12),
        Estado = reader.IsDBNull(13) ? "completada" : reader.GetString(13),
        ClientId = reader.IsDBNull(14) ? null : reader.GetInt32(14),
        ClientName = reader.IsDBNull(15) ? "" : reader.GetString(15),
        CashReceived = reader.IsDBNull(16) ? null : reader.GetDecimal(16),
        ChangeAmount = reader.IsDBNull(17) ? null : reader.GetDecimal(17),
        AnuladaEn = reader.IsDBNull(18) ? null : reader.GetDateTime(18),
        MotivoAnulacion = reader.IsDBNull(19) ? "" : reader.GetString(19)
    };

    public decimal GetTotalByDateRange(DateTime from, DateTime to)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(SUM(total), 0) FROM sales
            WHERE created_at BETWEEN @from AND @to AND estado <> 'anulada'";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);

        return Convert.ToDecimal(cmd.ExecuteScalar());
    }

    public decimal GetProfitByDateRange(DateTime from, DateTime to)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(SUM(total - iva_amount - total_cost), 0) FROM sales
            WHERE created_at BETWEEN @from AND @to AND estado <> 'anulada'";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);

        return Convert.ToDecimal(cmd.ExecuteScalar());
    }

    public decimal GetTodayTotal()
    {
        var today = DateTime.Today;
        return GetTotalByDateRange(today, today.AddDays(1).AddSeconds(-1));
    }

    public decimal GetMonthTotal()
    {
        var now = DateTime.Now;
        var firstDay = new DateTime(now.Year, now.Month, 1);
        var lastDay = firstDay.AddMonths(1).AddSeconds(-1);
        return GetTotalByDateRange(firstDay, lastDay);
    }

    public int GetSaleCount()
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sales WHERE estado <> 'anulada'";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public int GetAnnuledCountByDateRange(DateTime from, DateTime to)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sales WHERE created_at BETWEEN @from AND @to AND estado = 'anulada'";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public ObservableCollection<PaymentMethodSummary> GetSessionPaymentBreakdown(int sessionId)
    {
        var result = new ObservableCollection<PaymentMethodSummary>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(NULLIF(payment_method, ''), 'Sin método'), COUNT(*), COALESCE(SUM(total), 0)
            FROM sales
            WHERE cash_session_id = @id AND estado <> 'anulada'
            GROUP BY payment_method
            ORDER BY SUM(total) DESC";
        cmd.Parameters.AddWithValue("@id", sessionId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new PaymentMethodSummary
            {
                Method = reader.GetString(0),
                Count = Convert.ToInt32(reader.GetInt64(1)),
                Total = reader.GetDecimal(2)
            });
        }
        return result;
    }

    public (int Count, decimal Total) GetSessionAnnuledSummary(int sessionId)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COUNT(*), COALESCE(SUM(total), 0)
            FROM sales
            WHERE cash_session_id = @id AND estado = 'anulada'";
        cmd.Parameters.AddWithValue("@id", sessionId);
        using var reader = cmd.ExecuteReader();
        if (!reader.Read()) return (0, 0m);
        return (Convert.ToInt32(reader.GetInt64(0)), reader.GetDecimal(1));
    }
}
