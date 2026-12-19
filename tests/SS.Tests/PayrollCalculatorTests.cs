using System;
using SS.Services;

namespace SS.Tests;

public class PayrollCalculatorTests
{
    [Fact]
    public void Calculates_Inss_And_Ir_For_Salary_15000()
    {
        var result = PayrollCalculator.Calculate(15000m);

        Assert.Equal(1050m, result.InssEmployee);
        Assert.Equal(842.50m, result.Ir);
        Assert.Equal(13107.50m, result.Net);
        Assert.Equal(3225m, result.InssEmployer);
        Assert.Equal(300m, result.Inatec);
        Assert.Equal(18525m, result.EmployerCost);
    }

    [Fact]
    public void Calculates_Progressive_Ir_For_Salary_35000()
    {
        var result = PayrollCalculator.Calculate(35000m);

        Assert.Equal(2450m, result.InssEmployee);
        Assert.Equal(4595.83m, result.Ir);
        Assert.Equal(27954.17m, result.Net);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100000, 0)]
    [InlineData(200000, 15000)]
    [InlineData(350000, 45000)]
    [InlineData(500000, 82500)]
    [InlineData(600000, 112500)]
    public void Annual_Ir_Brackets(decimal annualIncome, decimal expected)
    {
        Assert.Equal(expected, PayrollCalculator.ComputeAnnualIr(annualIncome));
    }

    [Fact]
    public void Vacation_Balance_Follows_2_5_Days_Per_Month_And_Cap()
    {
        var hire = new DateTime(2026, 1, 1);
        Assert.Equal(15m, PayrollCalculator.VacationAccrued(hire, new DateTime(2026, 7, 1)));
        Assert.Equal(30m, PayrollCalculator.VacationAccrued(hire, new DateTime(2028, 1, 1)));
        Assert.Equal(11.5m, PayrollCalculator.VacationBalance(hire, 3.5m, new DateTime(2026, 7, 1)));
        Assert.Equal(0m, PayrollCalculator.VacationBalance(hire, 30m, new DateTime(2028, 1, 1)));
    }
}
