using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using SS.Data;
using SS.Models;
using SS.Services;

namespace SS.Dialogs;

public partial class QuickAddProductDialog : Window
{
    private readonly string _barcode;
    private readonly ProductRepository _productRepo;
    private readonly CategoryRepository _categoryRepo;
    private readonly SupplierRepository _supplierRepo;
    private List<Category> _categories = new();
    private List<Supplier> _suppliers = new();

    public Product? CreatedProduct { get; private set; }

    public QuickAddProductDialog() : this("", DatabaseConfig.ConnectionString) { }

    public QuickAddProductDialog(string barcode, string connectionString)
    {
        InitializeComponent();
        _barcode = barcode;
        _productRepo = new ProductRepository(connectionString);
        _categoryRepo = new CategoryRepository(connectionString);
        _supplierRepo = new SupplierRepository(connectionString);

        BarcodeBox.Text = barcode;
        BarcodeBox.TextChanged += OnBarcodeTextChanged;
        NameBox.TextChanged += (_, _) => HideError("Name");
        PriceBox.TextChanged += (_, _) => HideError("Price");
        CostBox.TextChanged += (_, _) => HideError("Cost");
        StockBox.TextChanged += (_, _) => HideError("Stock");
        MinStockBox.TextChanged += (_, _) => HideError("MinStock");
        CategoryCombo.SelectionChanged += (_, _) => HideError("Category");

        SaveButton.Click += OnSave;
        CancelButton.Click += OnCancel;

        LoadReferenceData();

        Opened += (_, _) => (string.IsNullOrEmpty(barcode) ? BarcodeBox : NameBox).Focus();
    }

    private void LoadReferenceData()
    {
        _categories = _categoryRepo.GetAll().ToList();
        CategoryCombo.ItemsSource = _categories;
        _suppliers = _supplierRepo.GetAll().ToList();
        SupplierCombo.ItemsSource = _suppliers;
    }

    private void OnBarcodeTextChanged(object? sender, TextChangedEventArgs e)
    {
        var tb = (TextBox)sender!;
        var cleaned = new string((tb.Text ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());

        if (cleaned.Length > 64)
            cleaned = cleaned[..64];

        if (tb.Text != cleaned)
        {
            var caret = tb.CaretIndex;
            tb.Text = cleaned;
            tb.CaretIndex = Math.Min(caret, cleaned.Length);
        }

        HideError("Barcode");
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        var (isValid, errorMsg, field) = ValidateInputs(out var price, out var cost, out var stock, out var minStock);

        if (!isValid)
        {
            ShowFieldError(field, errorMsg);
            return;
        }

        var selectedCategory = CategoryCombo.SelectedItem as Category;
        var selectedSupplier = SupplierCombo.SelectedItem as Supplier;

        var product = new Product
        {
            Name = NameBox.Text!.Trim(),
            Description = DescriptionBox.Text?.Trim() ?? "",
            Barcode = BarcodeBox.Text!.Trim(),
            Price = price,
            Cost = cost,
            Stock = stock,
            MinStock = minStock,
            CategoryId = selectedCategory?.Id ?? 0,
            SupplierId = selectedSupplier?.Id
        };

        try
        {
            _productRepo.Add(product);
            CreatedProduct = product;
            Close(true);
        }
        catch (Exception ex) when (DbErrors.IsDuplicateKey(ex))
        {
            ShowGlobalError($"Ya existe un producto con el código {product.Barcode}");
        }
        catch (Exception)
        {
            ShowGlobalError("Error al guardar el producto");
        }
    }

    private (bool isValid, string errorMsg, string field) ValidateInputs(
        out decimal price, out decimal cost, out int stock, out int minStock)
    {
        price = 0m;
        cost = 0m;
        stock = 0;
        minStock = 0;

        var barcode = BarcodeBox.Text?.Trim() ?? "";
        var name = NameBox.Text?.Trim() ?? "";

        if (string.IsNullOrEmpty(barcode))
            return (false, "El código de barras es obligatorio", "Barcode");

        if (string.IsNullOrEmpty(name))
            return (false, "El nombre del producto es obligatorio", "Name");

        if (name.Length < 3)
            return (false, "El nombre debe tener mínimo 3 caracteres", "Name");

        if (!InputValidator.TryParsePrice(PriceBox.Text, out price, out var priceError))
            return (false, priceError, "Price");

        var costText = (CostBox.Text ?? "").Trim();
        if (costText.Length > 0 && !InputValidator.TryParseMoney(costText, out cost, out var costError))
            return (false, costError, "Cost");

        if (CategoryCombo.SelectedItem == null)
            return (false, "Debe seleccionar una categoría", "Category");

        if (!InputValidator.TryParseStock(StockBox.Text, out stock, out var stockError))
            return (false, stockError, "Stock");

        if (!InputValidator.TryParseMinStock(MinStockBox.Text, out minStock, out var minStockError))
            return (false, minStockError, "MinStock");

        return (true, "", "");
    }

    private void ShowFieldError(string field, string message)
    {
        HideAllErrors();

        switch (field)
        {
            case "Barcode":
                BarcodeError.Text = message;
                BarcodeError.IsVisible = true;
                BarcodeBox.Classes.Add("error");
                break;
            case "Name":
                NameError.Text = message;
                NameError.IsVisible = true;
                NameBox.Classes.Add("error");
                break;
            case "Price":
                PriceError.Text = message;
                PriceError.IsVisible = true;
                PriceBox.Classes.Add("error");
                break;
            case "Cost":
                CostError.Text = message;
                CostError.IsVisible = true;
                CostBox.Classes.Add("error");
                break;
            case "Category":
                CategoryError.Text = message;
                CategoryError.IsVisible = true;
                break;
            case "Stock":
                StockError.Text = message;
                StockError.IsVisible = true;
                StockBox.Classes.Add("error");
                break;
            case "MinStock":
                MinStockError.Text = message;
                MinStockError.IsVisible = true;
                MinStockBox.Classes.Add("error");
                break;
        }
    }

    private void ShowGlobalError(string message)
    {
        ErrorText.Text = message;
        ErrorBorder.IsVisible = true;
    }

    private void HideError(string field)
    {
        switch (field)
        {
            case "Barcode":
                BarcodeError.IsVisible = false;
                BarcodeBox.Classes.Remove("error");
                break;
            case "Name":
                NameError.IsVisible = false;
                NameBox.Classes.Remove("error");
                break;
            case "Price":
                PriceError.IsVisible = false;
                PriceBox.Classes.Remove("error");
                break;
            case "Cost":
                CostError.IsVisible = false;
                CostBox.Classes.Remove("error");
                break;
            case "Category":
                CategoryError.IsVisible = false;
                break;
            case "Stock":
                StockError.IsVisible = false;
                StockBox.Classes.Remove("error");
                break;
            case "MinStock":
                MinStockError.IsVisible = false;
                MinStockBox.Classes.Remove("error");
                break;
        }
        ErrorBorder.IsVisible = false;
    }

    private void HideAllErrors()
    {
        BarcodeError.IsVisible = false;
        NameError.IsVisible = false;
        PriceError.IsVisible = false;
        CostError.IsVisible = false;
        CategoryError.IsVisible = false;
        StockError.IsVisible = false;
        MinStockError.IsVisible = false;
        ErrorBorder.IsVisible = false;
        BarcodeBox.Classes.Remove("error");
        NameBox.Classes.Remove("error");
        PriceBox.Classes.Remove("error");
        CostBox.Classes.Remove("error");
        StockBox.Classes.Remove("error");
        MinStockBox.Classes.Remove("error");
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }
}
