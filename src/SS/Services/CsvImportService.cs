using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MySqlConnector;
using SS.Data;
using SS.Models;

namespace SS.Services;

public class CsvImportRow
{
    public int Line { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "";
    public string Barcode { get; set; } = "";
    public int Quantity { get; set; }
    public decimal Cost { get; set; }
    public decimal Price { get; set; }
    public int MinStock { get; set; } = 5;
    public string Supplier { get; set; } = "";
    public bool IsUpdate { get; set; }

    public bool IsValid { get; set; }
    public string Field { get; set; } = "";
    public string Error { get; set; } = "";
    public string Suggestion { get; set; } = "";
    public string SourceValue { get; set; } = "";

    public string StatusLabel => IsValid ? (IsUpdate ? "Actualiza" : "Nuevo") : "Fallida";
    public string QuantityLabel => Quantity.ToString(CultureInfo.InvariantCulture);
    public string CostLabel => $"${Cost:F2}";
    public string PriceLabel => $"${Price:F2}";
}

public class CsvImportResult
{
    public List<CsvImportRow> ValidRows { get; } = new();
    public List<CsvImportRow> FailedRows { get; } = new();
    public int NewCount => ValidRows.Count(r => !r.IsUpdate);
    public int UpdateCount => ValidRows.Count(r => r.IsUpdate);
    public decimal EstimatedTotal => ValidRows.Sum(r => r.Quantity * r.Cost);
    public List<string> Warnings { get; } = new();
}

public class ImportOptions
{
    public bool IsReception { get; set; }
    public bool AllowNewCategories { get; set; }
    public int? SupplierId { get; set; }
    public int? UserId { get; set; }
}

public class ImportConfirmResult
{
    public int Created { get; set; }
    public int Updated { get; set; }
    public int? PurchaseId { get; set; }
    public decimal Total { get; set; }
    public int NewCategories { get; set; }
    public int NewSuppliers { get; set; }
}

public static class CsvImportService
{
    public const string ReceptionTemplate = "nombre;descripcion;categoria;codigo_barras;cantidad;costo;precio;stock_minimo;proveedor\n";
    public const string CatalogTemplate = "nombre;descripcion;categoria;codigo_barras;precio;costo;stock;stock_minimo\n";

    public static CsvImportResult Verify(string csvText, bool allowNewCategories, bool requireCost, bool requireQuantity)
    {
        var rows = ParseRows(csvText);
        var result = new CsvImportResult();
        if (rows.Count == 0)
        {
            result.Warnings.Add("El archivo está vacío o no tiene encabezados reconocibles.");
            return result;
        }

        var headers = rows[0].Select(NormalizeHeader).ToList();

        using var conn = new MySqlConnection(DatabaseConfig.ConnectionString);
        conn.Open();

        var categories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT name FROM categories";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                categories[NormalizeText(reader.GetString(0))] = reader.GetString(0);
        }

        var existingBarcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COALESCE(barcode, '') FROM products WHERE barcode IS NOT NULL AND barcode <> ''";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
                existingBarcodes.Add(reader.GetString(0));
        }

        var seenBarcodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 1; i < rows.Count; i++)
        {
            var cells = rows[i];
            if (cells.All(string.IsNullOrWhiteSpace)) continue;

            var row = new CsvImportRow { Line = i + 1, IsValid = true };
            row.Name = Cell(headers, cells, "nombre", "name", "producto");
            row.Description = Cell(headers, cells, "descripcion", "description");
            row.Category = Cell(headers, cells, "categoria", "category");
            row.Barcode = Cell(headers, cells, "codigo_barras", "codigo", "barcode", "codigo_de_barras");
            row.Supplier = Cell(headers, cells, "proveedor", "supplier");

            var qtyStr = Cell(headers, cells, "cantidad", "quantity", "stock");
            var costStr = Cell(headers, cells, "costo", "cost", "costo_unitario");
            var priceStr = Cell(headers, cells, "precio", "precio_venta", "price");
            var minStr = Cell(headers, cells, "stock_minimo", "min_stock", "minimo");

            void Fail(string field, string message, string suggestion = "")
            {
                row.IsValid = false;
                row.Field = field;
                row.Error = message;
                row.Suggestion = suggestion;
            }

            if (string.IsNullOrWhiteSpace(row.Name))
                Fail("nombre", "El nombre es obligatorio");
            else if (Regex.IsMatch(row.Name, @"^\d+$"))
                Fail("nombre", "El nombre no puede ser solo números");
            else if (row.Name.Trim().Length < 2)
                Fail("nombre", "El nombre es demasiado corto");

            if (row.IsValid && !string.IsNullOrWhiteSpace(row.Barcode))
            {
                if (seenBarcodes.Contains(row.Barcode.Trim()))
                    Fail("codigo_barras", "Código duplicado en el archivo");
                else if (row.Barcode.Contains(' '))
                    Fail("codigo_barras", "El código no puede contener espacios");
            }

            if (row.IsValid && !string.IsNullOrWhiteSpace(row.Category))
            {
                var key = NormalizeText(row.Category);
                if (!categories.ContainsKey(key) && !allowNewCategories)
                {
                    var suggestion = Closest(row.Category, categories.Keys);
                    Fail("categoria", $"Categoría desconocida: {row.Category}", suggestion);
                }
            }

            if (row.IsValid && requireQuantity)
            {
                if (!TryInt(qtyStr, out var qty) || qty <= 0)
                    Fail("cantidad", "La cantidad debe ser un entero mayor a 0");
                else
                    row.Quantity = qty;
            }
            else if (row.IsValid && !string.IsNullOrWhiteSpace(qtyStr))
            {
                if (!TryInt(qtyStr, out var qty) || qty < 0)
                    Fail("cantidad", "La cantidad debe ser un entero mayor o igual a 0");
                else
                    row.Quantity = qty;
            }

            if (row.IsValid)
            {
                if (string.IsNullOrWhiteSpace(priceStr) || !TryDec(priceStr, out var price) || price <= 0)
                    Fail("precio", "El precio debe ser un número mayor a 0");
                else
                    row.Price = price;
            }

            if (row.IsValid)
            {
                if (string.IsNullOrWhiteSpace(costStr))
                {
                    if (requireCost)
                        Fail("costo", "El costo es obligatorio");
                }
                else if (!TryDec(costStr, out var cost) || (requireCost && cost <= 0))
                {
                    Fail("costo", "El costo debe ser un número mayor a 0");
                }
                else
                {
                    row.Cost = cost;
                }
            }

            if (row.IsValid && !string.IsNullOrWhiteSpace(minStr))
            {
                if (!TryInt(minStr, out var min) || min < 0)
                    Fail("stock_minimo", "El stock mínimo debe ser un entero mayor o igual a 0");
                else
                    row.MinStock = min;
            }

            if (row.IsValid && !string.IsNullOrWhiteSpace(row.Barcode))
            {
                row.IsUpdate = existingBarcodes.Contains(row.Barcode.Trim());
                seenBarcodes.Add(row.Barcode.Trim());
            }

            if (row.IsValid && !string.IsNullOrWhiteSpace(row.Supplier))
            {
                if (row.Supplier.Trim().Length < 2)
                    Fail("proveedor", "El nombre del proveedor es demasiado corto");
            }

            if (row.IsValid && string.IsNullOrWhiteSpace(row.Barcode))
                result.Warnings.Add($"Fila {row.Line}: sin código de barras, se generará uno interno.");

            if (!row.IsValid)
                row.SourceValue = Cell(headers, cells, HeaderAliasesFor(row.Field));

            if (row.IsValid)
                result.ValidRows.Add(row);
            else
                result.FailedRows.Add(row);
        }

        if (result.ValidRows.Count == 0 && result.FailedRows.Count == 0)
            result.Warnings.Add("No se encontraron filas de datos en el archivo.");

        return result;
    }

    public static ImportConfirmResult Confirm(string connectionString, IReadOnlyList<CsvImportRow> rows, ImportOptions options)
    {
        var result = new ImportConfirmResult();
        if (rows.Count == 0) return result;

        using var conn = new MySqlConnection(connectionString);
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            var categories = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT id, name FROM categories";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    categories[NormalizeText(reader.GetString(1))] = reader.GetInt32(0);
            }

            var suppliers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT id, name FROM suppliers";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    suppliers[NormalizeText(reader.GetString(1))] = reader.GetInt32(0);
            }

            var productsByBarcode = new Dictionary<string, (int Id, int Stock, decimal Cost)>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT id, barcode, stock, cost FROM products WHERE barcode IS NOT NULL AND barcode <> ''";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    productsByBarcode[reader.GetString(1)] = (reader.GetInt32(0), reader.GetInt32(2), reader.GetDecimal(3));
            }

            var purchaseLines = new List<PurchaseRepository.PurchaseLine>();
            int? purchaseSupplierId = options.SupplierId;
            decimal purchaseTotal = 0m;

            foreach (var row in rows)
            {
                int? categoryId = null;
                if (!string.IsNullOrWhiteSpace(row.Category))
                {
                    var key = NormalizeText(row.Category);
                    if (!categories.TryGetValue(key, out var catId))
                    {
                        using var catInsert = conn.CreateCommand();
                        catInsert.Transaction = tx;
                        catInsert.CommandText = "INSERT INTO categories (name, icon, color) VALUES (@name, '', '#2563EB')";
                        catInsert.Parameters.AddWithValue("@name", row.Category.Trim());
                        catInsert.ExecuteNonQuery();
                        catId = (int)catInsert.LastInsertedId;
                        categories[key] = catId;
                        result.NewCategories++;
                    }
                    categoryId = catId;
                }

                int? supplierId = purchaseSupplierId;
                if (!string.IsNullOrWhiteSpace(row.Supplier))
                {
                    var key = NormalizeText(row.Supplier);
                    if (!suppliers.TryGetValue(key, out var supId))
                    {
                        using var supInsert = conn.CreateCommand();
                        supInsert.Transaction = tx;
                        supInsert.CommandText = "INSERT INTO suppliers (name) VALUES (@name)";
                        supInsert.Parameters.AddWithValue("@name", row.Supplier.Trim());
                        supInsert.ExecuteNonQuery();
                        supId = (int)supInsert.LastInsertedId;
                        suppliers[key] = supId;
                        result.NewSuppliers++;
                    }
                    supplierId ??= supId;
                }

                var barcode = row.Barcode.Trim();
                int productId;
                decimal unitCost = row.Cost;

                if (!string.IsNullOrWhiteSpace(barcode) && productsByBarcode.TryGetValue(barcode, out var existing))
                {
                    productId = existing.Id;
                    if (options.IsReception)
                    {
                        var newStock = existing.Stock + row.Quantity;
                        var newCost = newStock > 0
                            ? Math.Round((existing.Cost * existing.Stock + unitCost * row.Quantity) / newStock, 2, MidpointRounding.AwayFromZero)
                            : unitCost;

                        using var update = conn.CreateCommand();
                        update.Transaction = tx;
                        update.CommandText = @"
                            UPDATE products
                            SET price = @price, cost = @cost, stock = @stock,
                                description = CASE WHEN @description <> '' THEN @description ELSE description END,
                                category_id = COALESCE(@category_id, category_id),
                                min_stock = @min_stock,
                                supplier_id = COALESCE(@supplier_id, supplier_id)
                            WHERE id = @id";
                        update.Parameters.AddWithValue("@price", row.Price);
                        update.Parameters.AddWithValue("@cost", newCost);
                        update.Parameters.AddWithValue("@stock", newStock);
                        update.Parameters.AddWithValue("@description", row.Description ?? "");
                        update.Parameters.AddWithValue("@category_id", categoryId.HasValue ? (object)categoryId.Value : DBNull.Value);
                        update.Parameters.AddWithValue("@min_stock", row.MinStock);
                        update.Parameters.AddWithValue("@supplier_id", supplierId.HasValue ? (object)supplierId.Value : DBNull.Value);
                        update.Parameters.AddWithValue("@id", productId);
                        update.ExecuteNonQuery();

                        using var movement = conn.CreateCommand();
                        movement.Transaction = tx;
                        movement.CommandText = @"
                            INSERT INTO stock_movements (product_id, kind, quantity, reference)
                            VALUES (@product_id, 'recepcion', @qty, 'Recepción CSV')";
                        movement.Parameters.AddWithValue("@product_id", productId);
                        movement.Parameters.AddWithValue("@qty", row.Quantity);
                        movement.ExecuteNonQuery();

                        purchaseLines.Add(new PurchaseRepository.PurchaseLine(productId, row.Quantity, unitCost));
                        purchaseTotal += row.Quantity * unitCost;
                    }
                    else
                    {
                        using var update = conn.CreateCommand();
                        update.Transaction = tx;
                        update.CommandText = @"
                            UPDATE products
                            SET price = @price,
                                cost = CASE WHEN @cost > 0 THEN @cost ELSE cost END,
                                description = CASE WHEN @description <> '' THEN @description ELSE description END,
                                category_id = COALESCE(@category_id, category_id),
                                min_stock = @min_stock
                            WHERE id = @id";
                        update.Parameters.AddWithValue("@price", row.Price);
                        update.Parameters.AddWithValue("@cost", row.Cost);
                        update.Parameters.AddWithValue("@description", row.Description ?? "");
                        update.Parameters.AddWithValue("@category_id", categoryId.HasValue ? (object)categoryId.Value : DBNull.Value);
                        update.Parameters.AddWithValue("@min_stock", row.MinStock);
                        update.Parameters.AddWithValue("@id", productId);
                        update.ExecuteNonQuery();
                    }

                    result.Updated++;
                }
                else
                {
                    using var insert = conn.CreateCommand();
                    insert.Transaction = tx;
                    insert.CommandText = @"
                        INSERT INTO products (name, description, barcode, price, cost, stock, category_id, min_stock, supplier_id)
                        VALUES (@name, @description, @barcode, @price, @cost, @stock, @category_id, @min_stock, @supplier_id)";
                    insert.Parameters.AddWithValue("@name", row.Name.Trim());
                    insert.Parameters.AddWithValue("@description", row.Description ?? "");
                    insert.Parameters.AddWithValue("@barcode", string.IsNullOrWhiteSpace(barcode) ? DBNull.Value : barcode);
                    insert.Parameters.AddWithValue("@price", row.Price);
                    insert.Parameters.AddWithValue("@cost", row.Cost);
                    insert.Parameters.AddWithValue("@stock", options.IsReception ? row.Quantity : row.Quantity);
                    insert.Parameters.AddWithValue("@category_id", categoryId.HasValue ? (object)categoryId.Value : DBNull.Value);
                    insert.Parameters.AddWithValue("@min_stock", row.MinStock);
                    insert.Parameters.AddWithValue("@supplier_id", supplierId.HasValue ? (object)supplierId.Value : DBNull.Value);
                    insert.ExecuteNonQuery();
                    productId = (int)insert.LastInsertedId;

                    if (string.IsNullOrWhiteSpace(barcode))
                    {
                        using var internalCode = conn.CreateCommand();
                        internalCode.Transaction = tx;
                        internalCode.CommandText = "UPDATE products SET barcode = @code WHERE id = @id";
                        internalCode.Parameters.AddWithValue("@code", $"G{productId}");
                        internalCode.Parameters.AddWithValue("@id", productId);
                        internalCode.ExecuteNonQuery();
                    }

                    if (row.Quantity > 0)
                    {
                        using var movement = conn.CreateCommand();
                        movement.Transaction = tx;
                        movement.CommandText = @"
                            INSERT INTO stock_movements (product_id, kind, quantity, reference)
                            VALUES (@product_id, @kind, @qty, @reference)";
                        movement.Parameters.AddWithValue("@product_id", productId);
                        movement.Parameters.AddWithValue("@kind", options.IsReception ? "recepcion" : "importacion");
                        movement.Parameters.AddWithValue("@qty", row.Quantity);
                        movement.Parameters.AddWithValue("@reference", options.IsReception ? "Recepción CSV" : "Importación CSV");
                        movement.ExecuteNonQuery();
                    }

                    if (options.IsReception)
                    {
                        purchaseLines.Add(new PurchaseRepository.PurchaseLine(productId, row.Quantity, unitCost));
                        purchaseTotal += row.Quantity * unitCost;
                    }

                    result.Created++;
                }
            }

            if (options.IsReception && purchaseLines.Count > 0)
            {
                purchaseTotal = Math.Round(purchaseTotal, 2, MidpointRounding.AwayFromZero);
                int purchaseId;
                using (var purchaseInsert = conn.CreateCommand())
                {
                    purchaseInsert.Transaction = tx;
                    purchaseInsert.CommandText = @"
                        INSERT INTO purchases (supplier_id, user_id, total, status, created_at)
                        VALUES (@supplier_id, @user_id, @total, 'completada', NOW())";
                    purchaseInsert.Parameters.AddWithValue("@supplier_id", purchaseSupplierId.HasValue ? (object)purchaseSupplierId.Value : DBNull.Value);
                    purchaseInsert.Parameters.AddWithValue("@user_id", options.UserId.HasValue ? (object)options.UserId.Value : DBNull.Value);
                    purchaseInsert.Parameters.AddWithValue("@total", purchaseTotal);
                    purchaseInsert.ExecuteNonQuery();
                    purchaseId = (int)purchaseInsert.LastInsertedId;
                }

                foreach (var line in purchaseLines)
                {
                    using var itemInsert = conn.CreateCommand();
                    itemInsert.Transaction = tx;
                    itemInsert.CommandText = @"
                        INSERT INTO purchase_items (purchase_id, product_id, quantity, unit_cost)
                        VALUES (@purchase_id, @product_id, @quantity, @unit_cost)";
                    itemInsert.Parameters.AddWithValue("@purchase_id", purchaseId);
                    itemInsert.Parameters.AddWithValue("@product_id", line.ProductId);
                    itemInsert.Parameters.AddWithValue("@quantity", line.Quantity);
                    itemInsert.Parameters.AddWithValue("@unit_cost", line.UnitCost);
                    itemInsert.ExecuteNonQuery();
                }

                using (var expense = conn.CreateCommand())
                {
                    expense.Transaction = tx;
                    expense.CommandText = @"
                        INSERT INTO expenses (category, description, amount, expense_date, purchase_id)
                        VALUES ('compra', @description, @amount, NOW(), @purchase_id)";
                    expense.Parameters.AddWithValue("@description", $"Recepción compra #{purchaseId}");
                    expense.Parameters.AddWithValue("@amount", purchaseTotal);
                    expense.Parameters.AddWithValue("@purchase_id", purchaseId);
                    expense.ExecuteNonQuery();
                }

                result.PurchaseId = purchaseId;
                result.Total = purchaseTotal;
            }

            AuditRepository.Log(conn, tx, options.UserId,
                options.IsReception ? "recepcion_confirmada" : "importacion_confirmada",
                "productos", null,
                $"Creados: {result.Created}, actualizados: {result.Updated}");

            tx.Commit();
            return result;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public static string BuildFailedReportCsv(IEnumerable<CsvImportRow> failedRows)
    {
        var sb = new StringBuilder();
        sb.AppendLine("fila;campo;valor;motivo;sugerencia");
        foreach (var row in failedRows)
            sb.AppendLine(string.Join(";", new[]
            {
                row.Line.ToString(CultureInfo.InvariantCulture),
                Quote(row.Field),
                Quote(row.SourceValue),
                Quote(row.Error),
                Quote(row.Suggestion)
            }));
        return sb.ToString();
    }

    public static string BuildSalesCsv(IEnumerable<Sale> sales)
    {
        var sb = new StringBuilder();
        sb.AppendLine("id;fecha;cajero;cliente;estado;metodo_pago;subtotal;descuento;iva;total;efectivo_recibido;vuelto;costo;ganancia");
        foreach (var s in sales)
        {
            sb.AppendLine(string.Join(";", new[]
            {
                s.Id.ToString(CultureInfo.InvariantCulture),
                s.CreatedAt.ToString("yyyy-MM-dd HH:mm"),
                Quote(s.UserName),
                Quote(s.ClientName),
                Quote(s.Estado),
                Quote(s.PaymentMethod),
                s.Subtotal.ToString("0.00", CultureInfo.InvariantCulture),
                s.Discount.ToString("0.00", CultureInfo.InvariantCulture),
                s.IvaAmount.ToString("0.00", CultureInfo.InvariantCulture),
                s.Total.ToString("0.00", CultureInfo.InvariantCulture),
                (s.CashReceived ?? 0m).ToString("0.00", CultureInfo.InvariantCulture),
                (s.ChangeAmount ?? 0m).ToString("0.00", CultureInfo.InvariantCulture),
                s.TotalCost.ToString("0.00", CultureInfo.InvariantCulture),
                (s.Total - s.IvaAmount - s.TotalCost).ToString("0.00", CultureInfo.InvariantCulture)
            }));
        }
        return sb.ToString();
    }

    public static string BuildAccountingCsv(AccountingSummary summary, IEnumerable<ExpenseCategorySummary> categories)
    {
        var sb = new StringBuilder();
        sb.AppendLine("concepto;monto");
        sb.AppendLine($"Ingresos;{summary.Income:0.00}");
        sb.AppendLine($"Costo de ventas;{summary.SalesCost:0.00}");
        sb.AppendLine($"Gastos;{summary.Expenses:0.00}");
        sb.AppendLine($"Utilidad;{summary.Profit:0.00}");
        sb.AppendLine($"IVA recaudado;{summary.IvaCollected:0.00}");
        sb.AppendLine();
        sb.AppendLine("categoria_gasto;monto");
        foreach (var c in categories)
            sb.AppendLine($"{Quote(c.Category)};{c.Amount:0.00}");
        return sb.ToString();
    }

    public static string WriteToExports(string fileName, string content)
    {
        AppPaths.EnsureCreated();
        var safeName = string.IsNullOrWhiteSpace(fileName) ? $"export-{DateTime.Now:yyyyMMdd-HHmmss}.csv" : fileName;
        var path = System.IO.Path.Combine(AppPaths.ExportsDirectory, safeName);
        System.IO.File.WriteAllText(path, content, new UTF8Encoding(true));
        return path;
    }

    public static string WriteFailedReport(CsvImportResult result)
    {
        var content = BuildFailedReportCsv(result.FailedRows);
        return WriteToExports($"fallidas-{DateTime.Now:yyyyMMdd-HHmmss}.csv", content);
    }

    public static string WriteTemplate(bool reception)
    {
        AppPaths.EnsureCreated();
        var name = reception ? "plantilla-recepcion.csv" : "plantilla-catalogo.csv";
        var path = System.IO.Path.Combine(AppPaths.ExportsDirectory, name);
        System.IO.File.WriteAllText(path, reception ? ReceptionTemplate : CatalogTemplate, new UTF8Encoding(true));
        return path;
    }

    private static string[] HeaderAliasesFor(string field) => field switch
    {
        "nombre" => new[] { "nombre", "name", "producto" },
        "descripcion" => new[] { "descripcion", "description" },
        "categoria" => new[] { "categoria", "category" },
        "codigo_barras" => new[] { "codigo_barras", "codigo", "barcode", "codigo_de_barras" },
        "cantidad" => new[] { "cantidad", "quantity", "stock" },
        "costo" => new[] { "costo", "cost", "costo_unitario" },
        "precio" => new[] { "precio", "precio_venta", "price" },
        "stock_minimo" => new[] { "stock_minimo", "min_stock", "minimo" },
        "proveedor" => new[] { "proveedor", "supplier" },
        _ => Array.Empty<string>()
    };

    private static string Cell(List<string> headers, List<string> cells, params string[] names)
    {
        for (var i = 0; i < headers.Count && i < cells.Count; i++)
        {
            if (names.Contains(headers[i], StringComparer.OrdinalIgnoreCase))
                return cells[i].Trim();
        }
        return "";
    }

    private static string NormalizeHeader(string header)
    {
        var normalized = NormalizeText(header);
        return normalized switch
        {
            "codigo" or "codigo de barras" or "codigo_de_barras" or "barcode" => "codigo_barras",
            "nombre" or "name" or "producto" => "nombre",
            "descripcion" or "description" => "descripcion",
            "categoria" or "category" => "categoria",
            "cantidad" or "quantity" or "stock" => "cantidad",
            "costo" or "cost" or "costo_unitario" or "costo unitario" => "costo",
            "precio" or "precio_venta" or "price" or "precio c$" => "precio",
            "stock_minimo" or "min_stock" or "minimo" or "stock minimo" => "stock_minimo",
            "proveedor" or "supplier" => "proveedor",
            _ => normalized
        };
    }

    private static string NormalizeText(string value)
    {
        var normalized = value.Trim().ToLowerInvariant();
        var formD = normalized.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in formD)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static bool TryInt(string value, out int result)
    {
        return int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
    }

    private static bool TryDec(string value, out decimal result)
    {
        return decimal.TryParse(value.Trim().Replace(',', '.'),
            NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result);
    }

    private static string Closest(string value, IEnumerable<string> candidates)
    {
        var best = "";
        var bestDistance = int.MaxValue;
        var normalized = NormalizeText(value);
        foreach (var candidate in candidates)
        {
            var d = Levenshtein(normalized, candidate);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = candidate;
            }
        }
        return bestDistance <= Math.Max(2, normalized.Length / 2) ? best : "";
    }

    private static int Levenshtein(string a, string b)
    {
        var dp = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) dp[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) dp[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                dp[i, j] = Math.Min(Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1), dp[i - 1, j - 1] + cost);
            }
        }
        return dp[a.Length, b.Length];
    }

    private static List<List<string>> ParseRows(string content)
    {
        var rows = new List<List<string>>();
        if (string.IsNullOrWhiteSpace(content)) return rows;

        var lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var firstNonEmpty = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? "";
        var delimiter = firstNonEmpty.Count(c => c == ';') >= firstNonEmpty.Count(c => c == ',') ? ';' : ',';

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cells = new List<string>();
            var current = new StringBuilder();
            var inQuotes = false;

            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (inQuotes)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"')
                        {
                            current.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        current.Append(ch);
                    }
                }
                else
                {
                    if (ch == '"')
                        inQuotes = true;
                    else if (ch == delimiter)
                    {
                        cells.Add(current.ToString());
                        current.Clear();
                    }
                    else
                    {
                        current.Append(ch);
                    }
                }
            }
            cells.Add(current.ToString());
            rows.Add(cells);
        }

        return rows;
    }

    private static string Quote(string? value)
    {
        var text = value ?? "";
        if (text.Contains(';') || text.Contains('"') || text.Contains('\n'))
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        return text;
    }
}
