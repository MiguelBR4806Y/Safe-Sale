using System;
using System.Collections.ObjectModel;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class ExpenseRepository
{
    private readonly string _connectionString;

    public ExpenseRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public ObservableCollection<Expense> GetAll(DateTime from, DateTime to, string? category = null)
    {
        var result = new ObservableCollection<Expense>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT id, category, description, amount, expense_date, purchase_id, created_at
            FROM expenses
            WHERE expense_date BETWEEN @from AND @to
              AND (@category IS NULL OR category = @category)
            ORDER BY expense_date DESC, id DESC";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        cmd.Parameters.AddWithValue("@category", string.IsNullOrWhiteSpace(category) ? DBNull.Value : category);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(Read(reader));
        return result;
    }

    public int Add(Expense expense, int? userId = null)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO expenses (category, description, amount, expense_date, purchase_id)
            VALUES (@category, @description, @amount, @date, @purchase_id)";
        cmd.Parameters.AddWithValue("@category", expense.Category);
        cmd.Parameters.AddWithValue("@description", expense.Description ?? "");
        cmd.Parameters.AddWithValue("@amount", expense.Amount);
        cmd.Parameters.AddWithValue("@date", expense.ExpenseDate);
        cmd.Parameters.AddWithValue("@purchase_id", expense.PurchaseId.HasValue ? (object)expense.PurchaseId.Value : DBNull.Value);
        cmd.ExecuteNonQuery();
        expense.Id = (int)cmd.LastInsertedId;
        AuditRepository.Log(conn, null, userId, "gasto_creado", "gasto", expense.Id,
            $"{expense.Category}: ${expense.Amount:F2}");
        return expense.Id;
    }

    public void Update(Expense expense)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT purchase_id FROM expenses WHERE id = @id";
            check.Parameters.AddWithValue("@id", expense.Id);
            var value = check.ExecuteScalar();
            if (value != null && value != DBNull.Value)
                throw new InvalidOperationException("Un gasto que proviene de una compra no se puede editar; anule la compra.");
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE expenses
            SET category = @category, description = @description, amount = @amount, expense_date = @date
            WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", expense.Id);
        cmd.Parameters.AddWithValue("@category", expense.Category);
        cmd.Parameters.AddWithValue("@description", expense.Description ?? "");
        cmd.Parameters.AddWithValue("@amount", expense.Amount);
        cmd.Parameters.AddWithValue("@date", expense.ExpenseDate);
        cmd.ExecuteNonQuery();
    }

    public void Delete(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT purchase_id FROM expenses WHERE id = @id";
            check.Parameters.AddWithValue("@id", id);
            var value = check.ExecuteScalar();
            if (value != null && value != DBNull.Value)
                throw new InvalidOperationException("Un gasto que proviene de una compra no se puede eliminar; anule la compra.");
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM expenses WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public ObservableCollection<string> GetCategories()
    {
        var result = new ObservableCollection<string>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT category FROM expenses ORDER BY category";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(reader.GetString(0));
        return result;
    }

    public decimal GetTotal(DateTime from, DateTime to)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(SUM(amount), 0) FROM expenses WHERE expense_date BETWEEN @from AND @to";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        return Convert.ToDecimal(cmd.ExecuteScalar());
    }

    public ObservableCollection<ExpenseCategorySummary> GetByCategory(DateTime from, DateTime to)
    {
        var result = new ObservableCollection<ExpenseCategorySummary>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT category, COALESCE(SUM(amount), 0)
            FROM expenses
            WHERE expense_date BETWEEN @from AND @to
            GROUP BY category
            ORDER BY SUM(amount) DESC";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var name = reader.GetString(0);
            var amount = reader.GetDecimal(1);
            result.Add(new ExpenseCategorySummary { Category = name, Amount = amount });
        }
        return result;
    }

    private static Expense Read(MySqlDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Category = r.GetString(1),
        Description = r.IsDBNull(2) ? "" : r.GetString(2),
        Amount = r.GetDecimal(3),
        ExpenseDate = r.GetDateTime(4),
        PurchaseId = r.IsDBNull(5) ? null : r.GetInt32(5),
        CreatedAt = r.GetDateTime(6)
    };
}

public class ExpenseCategorySummary
{
    public string Category { get; set; } = "";
    public decimal Amount { get; set; }
    public string AmountLabel => $"${Amount:F2}";
}
