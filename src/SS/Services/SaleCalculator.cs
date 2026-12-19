using System;
using System.Collections.Generic;
using System.Linq;

namespace SS.Services;

public sealed class SaleLineInput
{
    public int ProductId { get; set; }
    public string Name { get; set; } = "";
    public int CategoryId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Cost { get; set; }
    public int Stock { get; set; }
}

public sealed class PromotionRule
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "porcentaje";
    public decimal Value { get; set; }
    public int? ProductId { get; set; }
    public int? CategoryId { get; set; }
}

public sealed class SaleLineComputation
{
    public int ProductId { get; set; }
    public string Name { get; set; } = "";
    public int CategoryId { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Cost { get; set; }
    public decimal Gross { get; set; }
    public decimal Discount { get; set; }
    public decimal Net => Gross - Discount;
    public decimal CostTotal => Cost * Quantity;
}

public sealed class SaleComputation
{
    public decimal GrossSubtotal { get; set; }
    public decimal PromotionDiscount { get; set; }
    public decimal ManualDiscount { get; set; }
    public decimal Discount { get; set; }
    public decimal Subtotal { get; set; }
    public decimal IvaAmount { get; set; }
    public decimal Total { get; set; }
    public decimal CostTotal { get; set; }
    public string PromotionSummary { get; set; } = "";
    public List<SaleLineComputation> Lines { get; set; } = new();
}

public static class SaleCalculator
{
    public static SaleComputation Compute(
        IEnumerable<SaleLineInput> inputs,
        IEnumerable<PromotionRule> promotions,
        decimal manualDiscount,
        decimal ivaRate)
    {
        var lines = inputs
            .Where(l => l.Quantity > 0)
            .Select(l => new SaleLineComputation
            {
                ProductId = l.ProductId,
                Name = l.Name,
                CategoryId = l.CategoryId,
                Quantity = l.Quantity,
                UnitPrice = l.UnitPrice,
                Cost = l.Cost,
                Gross = l.UnitPrice * l.Quantity
            })
            .ToList();

        if (lines.Count == 0)
            return new SaleComputation();

        var promoSummaries = new List<string>();

        foreach (var promo in promotions)
        {
            var matching = lines.Where(l => Matches(promo, l)).ToList();
            if (matching.Count == 0) continue;

            var totalBefore = matching.Sum(l => l.Discount);

            switch (promo.Kind)
            {
                case "porcentaje":
                {
                    var pct = Math.Clamp(promo.Value, 0m, 100m) / 100m;
                    foreach (var line in matching)
                    {
                        line.Discount = Math.Min(line.Gross, line.Discount + line.Gross * pct);
                    }
                    break;
                }
                case "monto":
                {
                    var eligible = matching.Sum(l => Math.Max(0m, l.Gross - l.Discount));
                    var toApply = Math.Min(Math.Max(0m, promo.Value), eligible);
                    if (eligible > 0 && toApply > 0)
                    {
                        foreach (var line in matching)
                        {
                            var remaining = Math.Max(0m, line.Gross - line.Discount);
                            var share = toApply * (remaining / eligible);
                            line.Discount = Math.Min(line.Gross, line.Discount + share);
                        }
                    }
                    break;
                }
                case "2x1":
                {
                    foreach (var line in matching)
                    {
                        var freeUnits = line.Quantity / 2;
                        line.Discount = Math.Min(line.Gross, line.Discount + freeUnits * line.UnitPrice);
                    }
                    break;
                }
            }

            var applied = matching.Sum(l => l.Discount) - totalBefore;
            if (applied > 0.005m)
                promoSummaries.Add($"{promo.Name}: -${applied:F2}");
        }

        var grossTotal = lines.Sum(l => l.Gross);
        var promoDiscount = lines.Sum(l => l.Discount);

        var maxManual = Math.Max(0m, grossTotal - promoDiscount);
        manualDiscount = Math.Min(Math.Max(0m, manualDiscount), maxManual);

        if (manualDiscount > 0 && grossTotal > 0)
        {
            foreach (var line in lines)
            {
                var share = manualDiscount * (line.Gross / grossTotal);
                line.Discount = Math.Min(line.Gross, line.Discount + share);
            }
        }

        var totalDiscount = Math.Min(lines.Sum(l => l.Discount), grossTotal);
        var subtotal = grossTotal - totalDiscount;
        var ivaAmount = Math.Round(subtotal * Math.Max(0m, ivaRate) / 100m, 2, MidpointRounding.AwayFromZero);
        var total = subtotal + ivaAmount;

        return new SaleComputation
        {
            GrossSubtotal = grossTotal,
            PromotionDiscount = promoDiscount,
            ManualDiscount = manualDiscount,
            Discount = totalDiscount,
            Subtotal = subtotal,
            IvaAmount = ivaAmount,
            Total = total,
            CostTotal = lines.Sum(l => l.CostTotal),
            PromotionSummary = string.Join(" · ", promoSummaries),
            Lines = lines
        };
    }

    private static bool Matches(PromotionRule promo, SaleLineComputation line)
    {
        if (promo.ProductId.HasValue)
            return promo.ProductId.Value == line.ProductId;
        if (promo.CategoryId.HasValue)
            return promo.CategoryId.Value == 0 || promo.CategoryId.Value == line.CategoryId;
        return true;
    }
}
