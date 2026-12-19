using System;
using System.Collections.ObjectModel;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class ClientRepository
{
    private readonly string _connectionString;

    public ClientRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public ObservableCollection<Client> GetAll()
    {
        var result = new ObservableCollection<Client>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT id, code, name, phone, email, credit_limit, credit_used, created_at
            FROM clients ORDER BY name";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public Client? GetById(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT id, code, name, phone, email, credit_limit, credit_used, created_at
            FROM clients WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public int Add(Client client)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        int id;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO clients (code, name, phone, email, credit_limit, credit_used)
                VALUES (@code, @name, @phone, @email, @limit, @used)";
            cmd.Parameters.AddWithValue("@code", "TMP" + Guid.NewGuid().ToString("N").Substring(0, 8));
            cmd.Parameters.AddWithValue("@name", client.Name);
            cmd.Parameters.AddWithValue("@phone", client.Phone ?? "");
            cmd.Parameters.AddWithValue("@email", client.Email ?? "");
            cmd.Parameters.AddWithValue("@limit", client.CreditLimit);
            cmd.Parameters.AddWithValue("@used", client.CreditUsed);
            cmd.ExecuteNonQuery();
            id = (int)cmd.LastInsertedId;
        }

        var code = $"C{id:D5}";
        using (var codeCmd = conn.CreateCommand())
        {
            codeCmd.Transaction = tx;
            codeCmd.CommandText = "UPDATE clients SET code = @code WHERE id = @id";
            codeCmd.Parameters.AddWithValue("@code", code);
            codeCmd.Parameters.AddWithValue("@id", id);
            codeCmd.ExecuteNonQuery();
        }

        AuditRepository.Log(conn, tx, null, "cliente_creado", "cliente", id, $"Cliente {client.Name} creado");
        tx.Commit();
        client.Id = id;
        client.Code = code;
        return id;
    }

    public void Update(Client client)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE clients
            SET name = @name, phone = @phone, email = @email, credit_limit = @limit
            WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", client.Id);
        cmd.Parameters.AddWithValue("@name", client.Name);
        cmd.Parameters.AddWithValue("@phone", client.Phone ?? "");
        cmd.Parameters.AddWithValue("@email", client.Email ?? "");
        cmd.Parameters.AddWithValue("@limit", client.CreditLimit);
        cmd.ExecuteNonQuery();
    }

    public void Delete(int clientId)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM sales WHERE client_id = @id";
            check.Parameters.AddWithValue("@id", clientId);
            if (Convert.ToInt64(check.ExecuteScalar()) > 0)
                throw new InvalidOperationException("No se puede eliminar un cliente con ventas registradas.");
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM clients WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", clientId);
        cmd.ExecuteNonQuery();
    }

    public Client AddPayment(int clientId, decimal amount, int? userId = null)
    {
        if (amount <= 0) throw new InvalidOperationException("El abono debe ser mayor a 0.");

        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        decimal used;
        using (var select = conn.CreateCommand())
        {
            select.Transaction = tx;
            select.CommandText = "SELECT credit_used FROM clients WHERE id = @id FOR UPDATE";
            select.Parameters.AddWithValue("@id", clientId);
            var value = select.ExecuteScalar();
            if (value == null || value == DBNull.Value)
                throw new InvalidOperationException("Cliente no encontrado.");
            used = Convert.ToDecimal(value);
        }

        if (amount > used)
            throw new InvalidOperationException($"El abono no puede superar el saldo pendiente (${used:F2}).");

        using (var update = conn.CreateCommand())
        {
            update.Transaction = tx;
            update.CommandText = "UPDATE clients SET credit_used = credit_used - @amount WHERE id = @id";
            update.Parameters.AddWithValue("@amount", amount);
            update.Parameters.AddWithValue("@id", clientId);
            update.ExecuteNonQuery();
        }

        AuditRepository.Log(conn, tx, userId, "abono_credito", "cliente", clientId,
            $"Abono de ${amount:F2} al cliente #{clientId}");
        tx.Commit();

        return GetById(clientId) ?? throw new InvalidOperationException("Cliente no encontrado.");
    }

    public ObservableCollection<Sale> GetSales(int clientId, int limit = 100)
    {
        var result = new ObservableCollection<Sale>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT s.id, s.user_id, COALESCE(u.username, 'Sistema'),
                   s.subtotal, s.iva_rate, s.iva_amount, s.total,
                   s.payment_method, s.created_at,
                   (SELECT COUNT(*) FROM sale_items si WHERE si.sale_id = s.id),
                   (SELECT COALESCE(SUM(si.quantity), 0) FROM sale_items si WHERE si.sale_id = s.id),
                   s.discount, s.total_cost, s.estado, s.client_id, c.name,
                   s.cash_received, s.change_amount, s.anulada_en, s.motivo_anulacion
            FROM sales s
            LEFT JOIN users u ON u.id = s.user_id
            LEFT JOIN clients c ON c.id = s.client_id
            WHERE s.client_id = @id
            ORDER BY s.created_at DESC
            LIMIT @limit";
        cmd.Parameters.AddWithValue("@id", clientId);
        cmd.Parameters.AddWithValue("@limit", limit);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new Sale
            {
                Id = reader.GetInt32(0),
                UserId = reader.IsDBNull(1) ? 0 : reader.GetInt32(1),
                UserName = reader.GetString(2),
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
            });
        }
        return result;
    }

    private static Client Read(MySqlDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Code = reader.GetString(1),
        Name = reader.GetString(2),
        Phone = reader.IsDBNull(3) ? "" : reader.GetString(3),
        Email = reader.IsDBNull(4) ? "" : reader.GetString(4),
        CreditLimit = reader.GetDecimal(5),
        CreditUsed = reader.GetDecimal(6),
        CreatedAt = reader.GetDateTime(7)
    };
}
