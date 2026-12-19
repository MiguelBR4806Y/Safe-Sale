using System.Collections.Generic;
using SS.Services;

namespace SS.Tests;

public class SaleCalculatorTests
{
    private static SaleLineInput Line(int id, int qty, decimal price, decimal cost = 0m, int categoryId = 1)
        => new() { ProductId = id, Name = $"P{id}", CategoryId = categoryId, Quantity = qty, UnitPrice = price, Cost = cost };

    [Fact]
    public void Applies_Percentage_Promotion_Per_Product()
    {
        var result = SaleCalculator.Compute(
            new[] { Line(1, 2, 10m, 6m) },
            new[] { new PromotionRule { Id = 1, Name = "10%", Kind = "porcentaje", Value = 10, ProductId = 1 } },
            0m, 0m);

        Assert.Equal(20m, result.GrossSubtotal);
        Assert.Equal(2m, result.Discount);
        Assert.Equal(18m, result.Subtotal);
        Assert.Equal(18m, result.Total);
        Assert.Equal(12m, result.CostTotal);
        Assert.Contains("10%", result.PromotionSummary);
    }

    [Fact]
    public void Applies_2x1_Promotion()
    {
        var result = SaleCalculator.Compute(
            new[] { Line(1, 3, 10m) },
            new[] { new PromotionRule { Id = 1, Name = "2x1", Kind = "2x1", Value = 0, ProductId = 1 } },
            0m, 0m);

        Assert.Equal(30m, result.GrossSubtotal);
        Assert.Equal(10m, result.Discount);
        Assert.Equal(20m, result.Total);
    }

    [Fact]
    public void Applies_Fixed_Amount_And_Manual_Discount_With_Iva()
    {
        var result = SaleCalculator.Compute(
            new[] { Line(1, 2, 50m) },
            new[] { new PromotionRule { Id = 1, Name = "5 off", Kind = "monto", Value = 5, CategoryId = 1 } },
            15m, 15m);

        Assert.Equal(100m, result.GrossSubtotal);
        Assert.Equal(20m, result.Discount);
        Assert.Equal(80m, result.Subtotal);
        Assert.Equal(12m, result.IvaAmount);
        Assert.Equal(92m, result.Total);
    }

    [Fact]
    public void Discount_Never_Exceeds_Gross_Subtotal()
    {
        var result = SaleCalculator.Compute(
            new[] { Line(1, 1, 10m) },
            new[] { new PromotionRule { Id = 1, Name = "Big", Kind = "monto", Value = 500 } },
            500m, 0m);

        Assert.Equal(10m, result.Discount);
        Assert.Equal(0m, result.Subtotal);
        Assert.Equal(0m, result.Total);
    }
}
