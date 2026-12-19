using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using MySqlConnector;

namespace SS.Data;

public class AccountingSummary
{
    public decimal Income { get; set; }
    public decimal SalesCost { get; set; }
    public decimal Expenses { get; set; }
    public decimal Profit { get; set; }
    public decimal MarginPct { get; set; }
    public decimal IvaCollected { get; set; }
    public int SalesCount { get; set; }

    public string IncomeLabel => $"${Income:F2}";
    public string SalesCostLabel => $"${SalesCost:F2}";
    public string ExpensesLabel => $"${Expenses:F2}";
    public string ProfitLabel => $"${Profit:F2}";
    public string MarginLabel => $"{MarginPct:0.##}%";
}

public class SeriesPoint
{
    public string Label { get; set; } = "";
    public decimal Sales { get; set; }
    public decimal Profit { get; set; }
    public string SalesLabel => $"${Sales:F2}";
    public string ProfitLabel => $"${Profit:F2}";
}

public class MarginRow
{
    public string ProductName { get; set; } = "";
    public int Units { get; set; }
    public decimal Revenue { get; set; }
    public decimal Cost { get; set; }
    public decimal Profit { get; set; }
    public decimal MarginPct { get; set; }
    public string RevenueLabel => $"${Revenue:F2}";
    public string CostLabel => $"${Cost:F2}";
    public string ProfitLabel => $"${Profit:F2}";
    public string MarginLabel => $"{MarginPct:0.##}%";
}

public class ReportRepository
{
    private readonly string _connectionString;

    public ReportRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public AccountingSummary GetAccountingSummary(DateTime from, DateTime to)
    {
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();

        var summary = new AccountingSummary();
        using (var sales = conn.CreateCommand())
        {
            sales.CommandText = @"
                SELECT COALESCE(SUM(total), 0),
                       COALESCE(SUM(total_cost), 0),
                       COALESCE(SUM(iva_amount), 0),
                       COUNT(*)
                FROM sales
                WHERE created_at BETWEEN @from AND @to AND estado <> 'anulada'";
            sales.Parameters.AddWithValue("@from", from);
            sales.Parameters.AddWithValue("@to", to);
            using var reader = sales.ExecuteReader();
            reader.Read();
            summary.Income = reader.GetDecimal(0);
            summary.SalesCost = reader.GetDecimal(1);
            summary.IvaCollected = reader.GetDecimal(2);
            summary.SalesCount = Convert.ToInt32(reader.GetInt64(3));
        }

        using (var expenses = conn.CreateCommand())
        {
            expenses.CommandText = "SELECT COALESCE(SUM(amount), 0) FROM expenses WHERE expense_date BETWEEN @from AND @to";
            expenses.Parameters.AddWithValue("@from", from);
            expenses.Parameters.AddWithValue("@to", to);
            summary.Expenses = Convert.ToDecimal(expenses.ExecuteScalar());
        }

        summary.Profit = summary.Income - summary.SalesCost - summary.Expenses;
        summary.MarginPct = summary.Income > 0 ? summary.Profit / summary.Income * 100m : 0m;

        return summary;
    }

    public ObservableCollection<SeriesPoint> GetSeries(DateTime from, DateTime to, bool monthly)
    {
        var result = new ObservableCollection<SeriesPoint>();
        var data = new Dictionary<string, (decimal Sales, decimal Profit)>();

        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        var format = monthly ? "%Y-%m" : "%Y-%m-%d";
        cmd.CommandText = $@"
            SELECT DATE_FORMAT(created_at, '{format}'), COALESCE(SUM(total), 0),
                   COALESCE(SUM(total - iva_amount - total_cost), 0)
            FROM sales
            WHERE created_at BETWEEN @from AND @to AND estado <> 'anulada'
            GROUP BY DATE_FORMAT(created_at, '{format}')
            ORDER BY 1";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            data[reader.GetString(0)] = (reader.GetDecimal(1), reader.GetDecimal(2));

        if (monthly)
        {
            var cursor = new DateTime(from.Year, from.Month, 1);
            var end = new DateTime(to.Year, to.Month, 1);
            while (cursor <= end)
            {
                var key = cursor.ToString("yyyy-MM");
                data.TryGetValue(key, out var value);
                result.Add(new SeriesPoint
                {
                    Label = cursor.ToString("MM/yyyy"),
                    Sales = value.Sales,
                    Profit = value.Profit
                });
                cursor = cursor.AddMonths(1);
            }
        }
        else
        {
            var cursor = from.Date;
            var end = to.Date;
            while (cursor <= end)
            {
                var key = cursor.ToString("yyyy-MM-dd");
                data.TryGetValue(key, out var value);
                result.Add(new SeriesPoint
                {
                    Label = cursor.ToString("dd/MM"),
                    Sales = value.Sales,
                    Profit = value.Profit
                });
                cursor = cursor.AddDays(1);
            }
        }

        return result;
    }

    public ObservableCollection<MarginRow> GetMargins(DateTime from, DateTime to)
    {
        var result = new ObservableCollection<MarginRow>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(p.name, 'Producto eliminado'),
                   SUM(si.quantity),
                   SUM(si.quantity * si.price_sold - si.discount_share),
                   SUM(si.quantity * si.cost_unit)
            FROM sale_items si
            INNER JOIN sales s ON s.id = si.sale_id
            LEFT JOIN products p ON p.id = si.product_id
            WHERE s.created_at BETWEEN @from AND @to AND s.estado <> 'anulada'
            GROUP BY si.product_id, p.name
            ORDER BY SUM(si.quantity * si.price_sold - si.discount_share) DESC";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var revenue = reader.GetDecimal(2);
            var cost = reader.GetDecimal(3);
            var profit = revenue - cost;
            result.Add(new MarginRow
            {
                ProductName = reader.GetString(0),
                Units = Convert.ToInt32(reader.GetDecimal(1)),
                Revenue = revenue,
                Cost = cost,
                Profit = profit,
                MarginPct = revenue > 0 ? profit / revenue * 100m : 0m
            });
        }
        return result;
    }

    public ObservableCollection<SaleRepository.PaymentMethodSummary> GetPaymentBreakdown(DateTime from, DateTime to)
    {
        var result = new ObservableCollection<SaleRepository.PaymentMethodSummary>();
        using var conn = new MySqlConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT COALESCE(NULLIF(payment_method, ''), 'Sin método'), COUNT(*), COALESCE(SUM(total), 0)
            FROM sales
            WHERE created_at BETWEEN @from AND @to AND estado <> 'anulada'
            GROUP BY payment_method
            ORDER BY SUM(total) DESC";
        cmd.Parameters.AddWithValue("@from", from);
        cmd.Parameters.AddWithValue("@to", to);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            result.Add(new SaleRepository.PaymentMethodSummary
            {
                Method = reader.GetString(0),
                Count = Convert.ToInt32(reader.GetInt64(1)),
                Total = reader.GetDecimal(2)
            });
        }
        return result;
    }
}
