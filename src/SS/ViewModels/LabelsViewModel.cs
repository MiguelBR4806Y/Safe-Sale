using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SS.Data;
using SS.Models;
using SS.Services;

namespace SS.ViewModels;

public partial class LabelRow : ObservableObject
{
    public Product Product { get; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private string _quantityText = "1";

    public LabelRow(Product product)
    {
        Product = product;
    }

    public string Name => Product.Name;
    public string BarcodeDisplay => string.IsNullOrWhiteSpace(Product.Barcode) ? $"Interno: G{Product.Id}" : Product.Barcode;
    public string PriceLabel => $"${Product.Price:F2}";
    public string StockLabel => $"{Product.Stock} uds";
    public string MarginLabel => $"{Product.MarginPercent:0.#}%";
    public string WarningLabel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Product.Barcode)) return "Se usará código interno";
            if (Product.Price <= 0) return "Precio en 0";
            if (Product.Stock <= 0) return "Sin stock";
            return "";
        }
    }
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningLabel);
}

public partial class LabelsViewModel : ViewModelBase
{
    private readonly ProductRepository _productRepo;

    [ObservableProperty]
    private ObservableCollection<LabelRow> _rows = new();

    [ObservableProperty]
    private string _selectedSummary = "0 productos seleccionados · 0 etiquetas";
    [ObservableProperty]
    private string _pageSummary = "0 hojas";
    [ObservableProperty]
    private string _warningSummary = "";
    [ObservableProperty]
    private string _statusMessage = "";
    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public ICommand SelectAllCommand { get; }
    public ICommand SelectNoneCommand { get; }
    public ICommand GenerateCommand { get; }
    public ICommand RefreshCommand { get; }

    public LabelsViewModel(string connectionString)
    {
        _productRepo = new ProductRepository(connectionString);
        SelectAllCommand = new RelayCommand(() => SetAllSelected(true));
        SelectNoneCommand = new RelayCommand(() => SetAllSelected(false));
        GenerateCommand = new RelayCommand(OnGenerate);
        RefreshCommand = new RelayCommand(LoadData);
        LoadData();
    }

    public void LoadData()
    {
        var selectedIds = Rows.Where(r => r.IsSelected).Select(r => r.Product.Id).ToHashSet();
        var qtyById = Rows.Where(r => r.IsSelected)
            .ToDictionary(r => r.Product.Id, r => r.QuantityText);

        Rows = new ObservableCollection<LabelRow>(
            _productRepo.GetAll().Select(p => new LabelRow(p)
            {
                IsSelected = selectedIds.Contains(p.Id),
                QuantityText = qtyById.TryGetValue(p.Id, out var qty) ? qty : "1"
            }));

        foreach (var row in Rows)
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(LabelRow.IsSelected) or nameof(LabelRow.QuantityText))
                    UpdateSummary();
            };

        UpdateSummary();
    }

    private void SetAllSelected(bool selected)
    {
        foreach (var row in Rows)
            row.IsSelected = selected;
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var selected = Rows.Where(r => r.IsSelected).ToList();
        var total = 0;
        foreach (var row in selected)
        {
            if (int.TryParse((row.QuantityText ?? "").Trim(), out var qty) && qty > 0)
                total += Math.Min(qty, 50);
        }
        SelectedSummary = $"{selected.Count} productos seleccionados · {total} etiquetas";
        PageSummary = $"{(total + 23) / 24} hojas (24 etiquetas por hoja)";
        var warnings = selected.Count(r => r.HasWarning);
        WarningSummary = warnings > 0 ? $"{warnings} productos con advertencias" : "";
    }

    private void OnGenerate()
    {
        var selected = Rows.Where(r => r.IsSelected).ToList();
        if (selected.Count == 0)
        {
            SetStatus("Seleccione al menos un producto.", "#D97706");
            return;
        }

        var items = new System.Collections.Generic.List<LabelItem>();
        foreach (var row in selected)
        {
            if (!int.TryParse((row.QuantityText ?? "").Trim(), out var qty) || qty < 1 || qty > 50)
            {
                SetStatus($"Cantidad inválida para {row.Name}. Use un entero entre 1 y 50.", "#DC2626");
                return;
            }

            if (string.IsNullOrWhiteSpace(row.Product.Barcode))
            {
                row.Product.Barcode = $"G{row.Product.Id}";
                _productRepo.Update(row.Product);
            }

            items.Add(new LabelItem(row.Product, qty));
        }

        try
        {
            var path = PdfService.GenerateLabels(DatabaseConfig.ConnectionString, items);
            var total = items.Sum(i => i.Quantity);
            var pages = (total + 23) / 24;
            SetStatus($"PDF generado ({total} etiquetas en {pages} hojas): {path}", "#16A34A");
            AppPaths.OpenInShell(path);
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo generar el PDF: {ex.Message}", "#DC2626");
        }
    }

    private void SetStatus(string message, string color)
    {
        StatusMessage = message;
        StatusColor = color;
    }
}
