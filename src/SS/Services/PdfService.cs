using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ZXing;
using ZXing.Common;
using SS.Data;
using SS.Models;

namespace SS.Services;

public sealed record LabelItem(Product Product, int Quantity);

public static class PdfService
{
    private const float PageWidth = 612f;
    private const float PageHeight = 792f;
    private const float Left = 40f;

    private sealed class PdfPage
    {
        public StringBuilder Ops { get; } = new();

        public void FillColor(float r, float g, float b)
            => Ops.AppendLine($"{Num(r)} {Num(g)} {Num(b)} rg");

        public void StrokeColor(float r, float g, float b)
            => Ops.AppendLine($"{Num(r)} {Num(g)} {Num(b)} RG");

        public void Rect(float x, float yTop, float w, float h, float r, float g, float b)
        {
            FillColor(r, g, b);
            Ops.AppendLine($"{Num(x)} {Num(PageHeight - yTop - h)} {Num(w)} {Num(h)} re f");
        }

        public void Line(float x1, float y1Top, float x2, float y2Top, float thickness = 0.6f,
            float r = 0.78f, float g = 0.82f, float b = 0.86f)
        {
            StrokeColor(r, g, b);
            Ops.AppendLine($"{Num(thickness)} w {Num(x1)} {Num(PageHeight - y1Top)} m {Num(x2)} {Num(PageHeight - y2Top)} l S");
        }

        public void Text(float x, float yTop, string? text, float size, bool bold = false,
            float r = 0.06f, float g = 0.09f, float b = 0.16f)
        {
            if (string.IsNullOrEmpty(text)) return;
            FillColor(r, g, b);
            var font = bold ? "/F2" : "/F1";
            Ops.AppendLine($"BT {font} {Num(size)} Tf {Num(x)} {Num(PageHeight - yTop)} Td ({Escape(text)}) Tj ET");
        }

        public void TextCentered(float centerX, float yTop, string? text, float size, bool bold = false,
            float r = 0.06f, float g = 0.09f, float b = 0.16f)
        {
            if (string.IsNullOrEmpty(text)) return;
            var width = Measure(text, size, bold);
            Text(centerX - width / 2f, yTop, text, size, bold, r, g, b);
        }

        public void TextRight(float rightX, float yTop, string? text, float size, bool bold = false,
            float r = 0.06f, float g = 0.09f, float b = 0.16f)
        {
            if (string.IsNullOrEmpty(text)) return;
            var width = Measure(text, size, bold);
            Text(rightX - width, yTop, text, size, bold, r, g, b);
        }
    }

    private static string Num(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static float Measure(string text, float size, bool bold)
    {
        var factor = bold ? 0.56f : 0.5f;
        return text.Length * size * factor;
    }

    private static string Escape(string text)
    {
        var sb = new StringBuilder();
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '(': sb.Append("\\("); break;
                case ')': sb.Append("\\)"); break;
                case '\n':
                case '\r': sb.Append(' '); break;
                default:
                    sb.Append(ch <= 255 ? ch : '?');
                    break;
            }
        }
        return sb.ToString();
    }

    private static byte[] BuildPdf(List<PdfPage> pages)
    {
        if (pages.Count == 0) pages.Add(new PdfPage());

        var objects = new List<byte[]>();

        void Add(string text) => objects.Add(Encoding.Latin1.GetBytes(text));

        Add("<< /Type /Catalog /Pages 2 0 R >>");

        var kids = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{5 + i * 2} 0 R"));
        Add($"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>");
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>");

        for (var i = 0; i < pages.Count; i++)
        {
            var contentObj = 6 + i * 2;
            Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(PageWidth)} {Num(PageHeight)}] " +
                $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentObj} 0 R >>");

            var bytes = Encoding.Latin1.GetBytes(pages[i].Ops.ToString());
            using var ms = new MemoryStream();
            var prefix = Encoding.ASCII.GetBytes($"<< /Length {bytes.Length} >>\nstream\n");
            ms.Write(prefix, 0, prefix.Length);
            ms.Write(bytes, 0, bytes.Length);
            var suffix = Encoding.ASCII.GetBytes("\nendstream");
            ms.Write(suffix, 0, suffix.Length);
            objects.Add(ms.ToArray());
        }

        using var output = new MemoryStream();
        var header = Encoding.ASCII.GetBytes("%PDF-1.4\n");
        output.Write(header, 0, header.Length);

        var offsets = new List<long>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(output.Position);
            var objHeader = Encoding.ASCII.GetBytes($"{i + 1} 0 obj\n");
            output.Write(objHeader, 0, objHeader.Length);
            output.Write(objects[i], 0, objects[i].Length);
            var end = Encoding.ASCII.GetBytes("\nendobj\n");
            output.Write(end, 0, end.Length);
        }

        var xrefPos = output.Position;
        var xref = new StringBuilder();
        xref.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            xref.Append($"{offset:D10} 00000 n \n");
        xref.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF");
        var xrefBytes = Encoding.ASCII.GetBytes(xref.ToString());
        output.Write(xrefBytes, 0, xrefBytes.Length);

        return output.ToArray();
    }

    public static string GenerateInvoice(string connectionString, int saleId)
    {
        var saleRepo = new SaleRepository(connectionString);
        var sale = saleRepo.GetById(saleId)
            ?? throw new InvalidOperationException("Venta no encontrada.");
        var items = saleRepo.GetItems(saleId);
        var settings = new SettingsRepository(connectionString).GetAll();
        Client? client = sale.ClientId.HasValue
            ? new ClientRepository(connectionString).GetById(sale.ClientId.Value)
            : null;

        var businessName = settings.GetValueOrDefault("business_name", "Safe-Sale");
        var address = settings.GetValueOrDefault("business_address", "");
        var phone = settings.GetValueOrDefault("business_phone", "");
        var email = settings.GetValueOrDefault("business_email", "");
        var taxId = settings.GetValueOrDefault("business_tax_id", "");

        var pages = new List<PdfPage>();
        var page = new PdfPage();
        pages.Add(page);
        float y = 50;

        page.TextLeft(Left, 50, businessName, 19, true);
        page.TextLeft(Left, 68, settings.GetValueOrDefault("business_slogan", ""), 8.5f, false, 0.35f, 0.4f, 0.47f);
        if (!string.IsNullOrWhiteSpace(address))
            page.TextLeft(Left, 84, address, 8.5f, false, 0.35f, 0.4f, 0.47f);
        var contact = string.Join("  ·  ", new[] { phone, email, taxId }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (contact.Length > 0)
            page.TextLeft(Left, 98, contact, 8.5f, false, 0.35f, 0.4f, 0.47f);

        page.TextRight(PageWidth - Left, 50, "FACTURA", 20, true);
        page.TextRight(PageWidth - Left, 70, $"No. {saleId:D6}", 11, true);
        page.TextRight(PageWidth - Left, 86, sale.CreatedAt.ToString("dd/MM/yyyy HH:mm"), 9, false, 0.35f, 0.4f, 0.47f);
        if (sale.IsAnulada)
            page.TextRight(PageWidth - Left, 104, "VENTA ANULADA", 12, true, 0.75f, 0.1f, 0.1f);

        page.Line(Left, 118, PageWidth - Left, 118, 1f, 0.1f, 0.15f, 0.22f);

        y = 142;
        if (client != null)
        {
            page.TextLeft(Left, y, "Cliente:", 9, true);
            page.TextLeft(Left + 48, y, $"{client.Name}  ({client.Code})", 9);
            var clientContact = string.Join("  ·  ", new[] { client.Phone, client.Email }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (clientContact.Length > 0)
                page.TextLeft(Left + 48, y + 14, clientContact, 8.5f, false, 0.35f, 0.4f, 0.47f);
            y += 32;
        }

        page.TextLeft(Left, y, "Cajero:", 9, true);
        page.TextLeft(Left + 48, y, sale.UserName, 9);
        page.TextLeft(280, y, "Método de pago:", 9, true);
        page.TextLeft(368, y, sale.PaymentMethod, 9);
        y += 20;

        void TableHeader(float headerY)
        {
            page.Rect(Left, headerY - 12, PageWidth - Left * 2, 20, 0.95f, 0.96f, 0.98f);
            page.TextLeft(Left + 6, headerY + 1, "PRODUCTO", 8.5f, true, 0.25f, 0.3f, 0.38f);
            page.TextRight(360, headerY + 1, "CANT.", 8.5f, true, 0.25f, 0.3f, 0.38f);
            page.TextRight(430, headerY + 1, "P. UNIT.", 8.5f, true, 0.25f, 0.3f, 0.38f);
            page.TextRight(490, headerY + 1, "DESC.", 8.5f, true, 0.25f, 0.3f, 0.38f);
            page.TextRight(PageWidth - Left, headerY + 1, "SUBTOTAL", 8.5f, true, 0.25f, 0.3f, 0.38f);
        }

        TableHeader(y + 14);
        y += 30;

        foreach (var item in items)
        {
            if (y > PageHeight - 190)
            {
                page = new PdfPage();
                pages.Add(page);
                y = 50;
                TableHeader(y + 14);
                y += 30;
            }

            var name = item.ProductName.Length > 40 ? item.ProductName[..37] + "..." : item.ProductName;
            page.TextLeft(Left + 6, y, name, 8.5f);
            page.TextRight(360, y, item.Quantity.ToString(), 8.5f);
            page.TextRight(430, y, $"${item.PriceSold:F2}", 8.5f);
            page.TextRight(490, y, $"${item.DiscountShare:F2}", 8.5f);
            page.TextRight(PageWidth - Left, y, $"${item.NetSubtotal:F2}", 8.5f);
            page.Line(Left, y + 5, PageWidth - Left, y + 5, 0.4f, 0.9f, 0.92f, 0.95f);
            y += 16;
        }

        if (y > PageHeight - 190)
        {
            page = new PdfPage();
            pages.Add(page);
            y = 50;
        }

        y += 12;
        page.Line(Left, y, PageWidth - Left, y, 0.8f);
        y += 18;

        void TotalLine(string label, string value, bool bold = false, float size = 9.5f,
            float r = 0.06f, float g = 0.09f, float b = 0.16f)
        {
            page.TextRight(470, y, label, size, bold, r, g, b);
            page.TextRight(PageWidth - Left, y, value, size, bold, r, g, b);
            y += 16;
        }

        TotalLine("Subtotal", $"${sale.Subtotal:F2}");
        if (sale.Discount > 0)
            TotalLine("Descuento", $"-${sale.Discount:F2}", false, 9.5f, 0.65f, 0.1f, 0.1f);
        if (sale.IvaAmount > 0)
            TotalLine($"IVA ({sale.IvaRate:0.##}%)", $"${sale.IvaAmount:F2}");
        TotalLine("TOTAL", $"${sale.Total:F2}", true, 12f);
        if (sale.CashReceived.HasValue)
            TotalLine("Efectivo recibido", $"${sale.CashReceived.Value:F2}", false, 9f, 0.35f, 0.4f, 0.47f);
        if (sale.ChangeAmount.HasValue && sale.ChangeAmount.Value > 0)
            TotalLine("Vuelto", $"${sale.ChangeAmount.Value:F2}", false, 9f, 0.35f, 0.4f, 0.47f);

        if (sale.IsAnulada)
        {
            y += 8;
            page.TextLeft(Left, y, $"Anulada el {sale.AnuladaEn:dd/MM/yyyy HH:mm}. Motivo: {sale.MotivoAnulacion}", 8.5f, false, 0.75f, 0.1f, 0.1f);
        }

        page.TextCentered(PageWidth / 2f, PageHeight - 48, "Gracias por su compra", 9, false, 0.35f, 0.4f, 0.47f);

        AppPaths.EnsureCreated();
        var path = Path.Combine(AppPaths.InvoicesDirectory, $"venta-{saleId}.pdf");
        File.WriteAllBytes(path, BuildPdf(pages));
        return path;
    }

    public static string GenerateLabels(string connectionString, IReadOnlyList<LabelItem> labelItems)
    {
        if (labelItems.Count == 0)
            throw new InvalidOperationException("Seleccione al menos un producto para etiquetar.");

        var totalLabels = labelItems.Sum(i => i.Quantity);
        if (totalLabels > 2000)
            throw new InvalidOperationException("El máximo es 2000 etiquetas por PDF.");

        var settings = new SettingsRepository(connectionString);
        var businessName = settings.Get("business_name", "Safe-Sale");

        var pages = new List<PdfPage>();
        var current = new PdfPage();
        pages.Add(current);

        var margin = 24f;
        var cols = 4;
        var rows = 6;
        var cellW = (PageWidth - margin * 2) / cols;
        var cellH = (PageHeight - margin * 2) / rows;

        var index = 0;
        foreach (var item in labelItems)
        {
            var product = item.Product;
            var code = string.IsNullOrWhiteSpace(product.Barcode) ? $"G{product.Id}" : product.Barcode;

            for (var copy = 0; copy < item.Quantity; copy++)
            {
                var slot = index % (cols * rows);
                if (slot == 0 && index > 0)
                {
                    current = new PdfPage();
                    pages.Add(current);
                }

                var col = slot % cols;
                var row = slot / cols;
                var x = margin + col * cellW;
                var y = margin + row * cellH;

                current.Line(x, y + cellH, x + cellW, y + cellH, 0.4f, 0.82f, 0.85f, 0.88f);
                current.Line(x, y, x, y + cellH, 0.4f, 0.82f, 0.85f, 0.88f);

                DrawBarcode(current, code, x + 8, y + 8, cellW - 16, 38);

                var displayName = product.Name.Length > 28 ? product.Name[..25] + "..." : product.Name;
                current.TextCentered(x + cellW / 2f, y + 60, displayName, 7.5f, true);

                if (!string.IsNullOrWhiteSpace(product.Description))
                {
                    var desc = product.Description.Length > 34 ? product.Description[..31] + "..." : product.Description;
                    current.TextCentered(x + cellW / 2f, y + 72, desc, 6f, false, 0.35f, 0.4f, 0.47f);
                }

                current.TextCentered(x + cellW / 2f, y + 92, $"${product.Price:F2}", 10f, true);
                current.TextCentered(x + cellW / 2f, y + 108, businessName, 6f, false, 0.45f, 0.5f, 0.57f);

                index++;
            }
        }

        AppPaths.EnsureCreated();
        var path = Path.Combine(AppPaths.LabelsDirectory, $"etiquetas-{DateTime.Now:yyyyMMdd-HHmmss}.pdf");
        File.WriteAllBytes(path, BuildPdf(pages));
        return path;
    }

    private static void DrawBarcode(PdfPage page, string content, float x, float yTop, float width, float height)
    {
        try
        {
            var writer = new ZXing.OneD.Code128Writer();
            var matrix = writer.encode(content, BarcodeFormat.CODE_128, 260, 64);
            if (matrix == null || matrix.Width <= 0) return;

            var midRow = matrix.Height / 2;
            var moduleWidth = width / matrix.Width;
            var inBar = false;
            var runStart = 0;

            for (var col = 0; col <= matrix.Width; col++)
            {
                var isBlack = col < matrix.Width && matrix[col, midRow];
                if (isBlack && !inBar)
                {
                    inBar = true;
                    runStart = col;
                }
                else if (!isBlack && inBar)
                {
                    inBar = false;
                    var barX = x + runStart * moduleWidth;
                    var barW = (col - runStart) * moduleWidth;
                    page.Rect(barX, yTop, barW, height, 0, 0, 0);
                }
            }
        }
        catch
        {
            // Si el código no es válido para Code128 se muestra igualmente el texto.
        }
    }

    private static void TextLeft(this PdfPage page, float x, float yTop, string? text, float size,
        bool bold = false, float r = 0.06f, float g = 0.09f, float b = 0.16f)
        => page.Text(x, yTop, text, size, bold, r, g, b);
}
