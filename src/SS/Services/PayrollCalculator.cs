using System;

namespace SS.Services;

public class PayrollResult
{
    public decimal Gross { get; set; }
    public decimal InssEmployee { get; set; }
    public decimal Ir { get; set; }
    public decimal Net { get; set; }
    public decimal InssEmployer { get; set; }
    public decimal Inatec { get; set; }
    public decimal EmployerCost { get; set; }
    public decimal AguinaldoProvision { get; set; }
    public string GrossLabel => $"${Gross:F2}";
    public string InssEmployeeLabel => $"${InssEmployee:F2}";
    public string IrLabel => $"${Ir:F2}";
    public string NetLabel => $"${Net:F2}";
    public string InssEmployerLabel => $"${InssEmployer:F2}";
    public string InatecLabel => $"${Inatec:F2}";
    public string EmployerCostLabel => $"${EmployerCost:F2}";
}

public static class PayrollCalculator
{
    public const decimal InssEmployeeRate = 0.07m;
    public const decimal InssEmployerSmallRate = 0.215m;
    public const decimal InssEmployerLargeRate = 0.225m;
    public const decimal InatecRate = 0.02m;
    public const decimal VacationDaysPerMonth = 2.5m;
    public const decimal VacationMaxDays = 30m;

    public static PayrollResult Calculate(decimal gross, bool largeEmployer = false)
    {
        if (gross < 0) gross = 0;
        var inssEmployee = Math.Round(gross * InssEmployeeRate, 2, MidpointRounding.AwayFromZero);
        var taxableMonthly = gross - inssEmployee;
        var projectedAnnual = taxableMonthly * 12m;
        var annualIr = ComputeAnnualIr(projectedAnnual);
        var monthlyIr = Math.Round(annualIr / 12m, 2, MidpointRounding.AwayFromZero);

        var inssEmployer = Math.Round(gross * (largeEmployer ? InssEmployerLargeRate : InssEmployerSmallRate), 2, MidpointRounding.AwayFromZero);
        var inatec = Math.Round(gross * InatecRate, 2, MidpointRounding.AwayFromZero);

        return new PayrollResult
        {
            Gross = Math.Round(gross, 2, MidpointRounding.AwayFromZero),
            InssEmployee = inssEmployee,
            Ir = monthlyIr,
            Net = Math.Round(gross - inssEmployee - monthlyIr, 2, MidpointRounding.AwayFromZero),
            InssEmployer = inssEmployer,
            Inatec = inatec,
            EmployerCost = Math.Round(gross + inssEmployer + inatec, 2, MidpointRounding.AwayFromZero),
            AguinaldoProvision = Math.Round(gross / 12m, 2, MidpointRounding.AwayFromZero)
        };
    }

    public static decimal ComputeAnnualIr(decimal annualIncome)
    {
        if (annualIncome <= 100000m) return 0m;
        if (annualIncome <= 200000m) return (annualIncome - 100000m) * 0.15m;
        if (annualIncome <= 350000m) return 15000m + (annualIncome - 200000m) * 0.20m;
        if (annualIncome <= 500000m) return 45000m + (annualIncome - 350000m) * 0.25m;
        return 82500m + (annualIncome - 500000m) * 0.30m;
    }

    public static decimal VacationAccrued(DateTime hireDate, DateTime asOf)
    {
        if (hireDate > asOf) return 0m;
        var months = (asOf.Year - hireDate.Year) * 12 + (asOf.Month - hireDate.Month);
        if (asOf.Day < hireDate.Day) months--;
        if (months < 0) months = 0;
        return Math.Min(months * VacationDaysPerMonth, VacationMaxDays);
    }

    public static decimal VacationBalance(DateTime? hireDate, decimal takenDays, DateTime asOf)
    {
        var accrued = hireDate.HasValue ? VacationAccrued(hireDate.Value, asOf) : 0m;
        return Math.Max(0m, accrued - takenDays);
    }
}
