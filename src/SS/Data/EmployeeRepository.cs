using System;
using System.Collections.ObjectModel;
using MySqlConnector;
using SS.Models;

namespace SS.Data;

public class EmployeeRepository
{
    private readonly string _connectionString;

    public EmployeeRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public ObservableCollection<Employee> GetAll()
    {
        var result = new ObservableCollection<Employee>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT id, name, position, salary, active, hire_date, user_id, commission_pct, created_at
            FROM employees ORDER BY active DESC, name";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(ReadEmployee(reader));
        return result;
    }

    public int Add(Employee e)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO employees (name, position, salary, active, hire_date, user_id, commission_pct)
            VALUES (@name, @position, @salary, @active, @hire_date, @user_id, @commission_pct)";
        Bind(cmd, e);
        cmd.ExecuteNonQuery();
        e.Id = (int)cmd.LastInsertedId;
        AuditRepository.Log(conn, null, null, "empleado_creado", "empleado", e.Id, $"Empleado {e.Name}");
        return e.Id;
    }

    public void Update(Employee e)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE employees
            SET name = @name, position = @position, salary = @salary, active = @active,
                hire_date = @hire_date, user_id = @user_id, commission_pct = @commission_pct
            WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", e.Id);
        Bind(cmd, e);
        cmd.ExecuteNonQuery();
    }

    public void Delete(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM employees WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    private static void Bind(MySqlCommand cmd, Employee e)
    {
        cmd.Parameters.AddWithValue("@name", e.Name);
        cmd.Parameters.AddWithValue("@position", e.Position ?? "");
        cmd.Parameters.AddWithValue("@salary", e.Salary);
        cmd.Parameters.AddWithValue("@active", e.Active ? 1 : 0);
        cmd.Parameters.AddWithValue("@hire_date", e.HireDate.HasValue ? (object)e.HireDate.Value.Date : DBNull.Value);
        cmd.Parameters.AddWithValue("@user_id", e.UserId.HasValue ? (object)e.UserId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@commission_pct", e.CommissionPct);
    }

    public ObservableCollection<Bonus> GetBonuses(int? employeeId = null)
    {
        var result = new ObservableCollection<Bonus>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT b.id, b.employee_id, COALESCE(e.name, ''), b.concept, b.amount, b.bonus_date, b.recurring
            FROM bonuses b
            LEFT JOIN employees e ON e.id = b.employee_id
            WHERE (@employee_id IS NULL OR b.employee_id = @employee_id)
            ORDER BY b.bonus_date DESC, b.id DESC";
        cmd.Parameters.AddWithValue("@employee_id", employeeId.HasValue ? (object)employeeId.Value : DBNull.Value);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new Bonus
            {
                Id = reader.GetInt32(0),
                EmployeeId = reader.GetInt32(1),
                EmployeeName = reader.GetString(2),
                Concept = reader.GetString(3),
                Amount = reader.GetDecimal(4),
                Date = reader.GetDateTime(5),
                Recurring = reader.GetBoolean(6)
            });
        }
        return result;
    }

    public void AddBonus(Bonus b)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO bonuses (employee_id, concept, amount, bonus_date, recurring)
            VALUES (@employee_id, @concept, @amount, @date, @recurring)";
        cmd.Parameters.AddWithValue("@employee_id", b.EmployeeId);
        cmd.Parameters.AddWithValue("@concept", b.Concept);
        cmd.Parameters.AddWithValue("@amount", b.Amount);
        cmd.Parameters.AddWithValue("@date", b.Date.Date);
        cmd.Parameters.AddWithValue("@recurring", b.Recurring ? 1 : 0);
        cmd.ExecuteNonQuery();
        b.Id = (int)cmd.LastInsertedId;
    }

    public void DeleteBonus(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM bonuses WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public ObservableCollection<Vacation> GetVacations(int? employeeId = null)
    {
        var result = new ObservableCollection<Vacation>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT id, employee_id, days, taken_date, COALESCE(note, '')
            FROM vacations
            WHERE (@employee_id IS NULL OR employee_id = @employee_id)
            ORDER BY taken_date DESC, id DESC";
        cmd.Parameters.AddWithValue("@employee_id", employeeId.HasValue ? (object)employeeId.Value : DBNull.Value);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new Vacation
            {
                Id = reader.GetInt32(0),
                EmployeeId = reader.GetInt32(1),
                Days = reader.GetDecimal(2),
                TakenDate = reader.GetDateTime(3),
                Note = reader.GetString(4)
            });
        }
        return result;
    }

    public void AddVacation(Vacation v)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO vacations (employee_id, days, taken_date, note)
            VALUES (@employee_id, @days, @date, @note)";
        cmd.Parameters.AddWithValue("@employee_id", v.EmployeeId);
        cmd.Parameters.AddWithValue("@days", v.Days);
        cmd.Parameters.AddWithValue("@date", v.TakenDate.Date);
        cmd.Parameters.AddWithValue("@note", v.Note ?? "");
        cmd.ExecuteNonQuery();
        v.Id = (int)cmd.LastInsertedId;
    }

    public void DeleteVacation(int id)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM vacations WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public decimal GetBonusTotalForPeriod(int employeeId, DateTime monthStart, DateTime monthEnd)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(SUM(CASE WHEN recurring = 1 AND bonus_date <= @end
                                    THEN amount
                                    WHEN bonus_date BETWEEN @start AND @end
                                    THEN amount
                                    ELSE 0 END), 0)
            FROM bonuses WHERE employee_id = @id";
        cmd.Parameters.AddWithValue("@id", employeeId);
        cmd.Parameters.AddWithValue("@start", monthStart.Date);
        cmd.Parameters.AddWithValue("@end", monthEnd.Date);
        return Convert.ToDecimal(cmd.ExecuteScalar());
    }

    public decimal GetCommissionForUser(int? userId, decimal pct, DateTime from, DateTime to)
    {
        if (!userId.HasValue || pct <= 0m) return 0m;
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(SUM(total - iva_amount), 0) FROM sales
            WHERE user_id = @id AND estado <> 'anulada' AND created_at BETWEEN @from AND @to";
        cmd.Parameters.AddWithValue("@id", userId.Value);
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        var sales = Convert.ToDecimal(cmd.ExecuteScalar());
        return Math.Round(sales * pct / 100m, 2, MidpointRounding.AwayFromZero);
    }

    public decimal GetUserSalesTotal(int userId, DateTime from, DateTime to)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(SUM(total - iva_amount), 0) FROM sales
            WHERE user_id = @id AND estado <> 'anulada' AND created_at BETWEEN @from AND @to";
        cmd.Parameters.AddWithValue("@id", userId);
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        return Convert.ToDecimal(cmd.ExecuteScalar());
    }

    private static Employee ReadEmployee(MySqlDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Name = r.GetString(1),
        Position = r.IsDBNull(2) ? "" : r.GetString(2),
        Salary = r.GetDecimal(3),
        Active = r.GetBoolean(4),
        HireDate = r.IsDBNull(5) ? null : r.GetDateTime(5),
        UserId = r.IsDBNull(6) ? null : r.GetInt32(6),
        CommissionPct = r.IsDBNull(7) ? 0m : r.GetDecimal(7),
        CreatedAt = r.GetDateTime(8)
    };
}
