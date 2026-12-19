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

public partial class ImportViewModel : ViewModelBase
{
    private readonly SupplierRepository _supplierRepo;
    private readonly int _userId;

    [ObservableProperty]
    private bool _isReception = true;

    [ObservableProperty]
    private bool _allowNewCategories;

    [ObservableProperty]
    private string _csvText = "";

    [ObservableProperty]
    private string _csvPath = "";

    [ObservableProperty]
    private ObservableCollection<Supplier> _suppliers = new();

    [ObservableProperty]
    private Supplier? _selectedSupplier;

    [ObservableProperty]
    private ObservableCollection<CsvImportRow> _validRows = new();

    [ObservableProperty]
    private ObservableCollection<CsvImportRow> _failedRows = new();

    [ObservableProperty]
    private string _validSummary = "Sin verificar";

    [ObservableProperty]
    private string _failedSummary = "0 fallidas";

    [ObservableProperty]
    private string _estimatedTotal = "$0.00";

    [ObservableProperty]
    private string _warningsText = "";

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public bool IsCatalog => !IsReception;
    public bool ShowSupplierSelection => IsReception;
    public bool HasValidRows => ValidRows.Count > 0;
    public bool HasFailedRows => FailedRows.Count > 0;
    public string ModeDescription => IsReception
        ? "Recepción de proveedor: valida el CSV, suma stock, recalcula el costo promedio y genera la compra y el gasto."
        : "Importación de catálogo: crea productos nuevos y actualiza los existentes por código de barras.";
    public string TemplateButtonLabel => IsReception ? "Descargar plantilla de recepción" : "Descargar plantilla de catálogo";

    public ICommand VerifyCommand { get; }
    public ICommand ConfirmCommand { get; }
    public ICommand ExportFailedCommand { get; }
    public ICommand TemplateCommand { get; }
    public ICommand ClearCommand { get; }

    public ImportViewModel(string connectionString, User user)
    {
        _supplierRepo = new SupplierRepository(connectionString);
        _userId = user.Id;

        VerifyCommand = new RelayCommand(OnVerify);
        ConfirmCommand = new RelayCommand(OnConfirm);
        ExportFailedCommand = new RelayCommand(OnExportFailed);
        TemplateCommand = new RelayCommand(OnTemplate);
        ClearCommand = new RelayCommand(OnClear);

        LoadSuppliers();
    }

    private void LoadSuppliers()
    {
        var selectedId = SelectedSupplier?.Id;
        Suppliers = _supplierRepo.GetAll();
        if (selectedId.HasValue)
            SelectedSupplier = Suppliers.FirstOrDefault(s => s.Id == selectedId.Value);
    }

    partial void OnIsReceptionChanged(bool value)
    {
        OnPropertyChanged(nameof(IsCatalog));
        OnPropertyChanged(nameof(ShowSupplierSelection));
        OnPropertyChanged(nameof(ModeDescription));
        OnPropertyChanged(nameof(TemplateButtonLabel));
    }

    public void LoadFileText(string text, string path = "")
    {
        CsvText = text;
        CsvPath = path;
        OnVerify();
    }

    private void OnClear()
    {
        CsvText = "";
        CsvPath = "";
        ValidRows = new ObservableCollection<CsvImportRow>();
        FailedRows = new ObservableCollection<CsvImportRow>();
        ValidSummary = "Sin verificar";
        FailedSummary = "0 fallidas";
        EstimatedTotal = "$0.00";
        WarningsText = "";
        StatusMessage = "";
        NotifyRowState();
    }

    private void OnVerify()
    {
        if (string.IsNullOrWhiteSpace(CsvText))
        {
            SetStatus("Pegue el contenido CSV o seleccione un archivo.", "#D97706");
            return;
        }

        try
        {
            var result = CsvImportService.Verify(CsvText, AllowNewCategories, IsReception, IsReception);
            ValidRows = new ObservableCollection<CsvImportRow>(result.ValidRows);
            FailedRows = new ObservableCollection<CsvImportRow>(result.FailedRows);
            ValidSummary = $"{result.ValidRows.Count} válidas ({result.NewCount} nuevas, {result.UpdateCount} actualizan)";
            FailedSummary = $"{result.FailedRows.Count} fallidas";
            EstimatedTotal = $"${result.EstimatedTotal:F2}";
            WarningsText = result.Warnings.Count > 0
                ? string.Join(" | ", result.Warnings)
                : "";
            NotifyRowState();
            SetStatus($"Verificación lista: {ValidRows.Count} filas válidas, {FailedRows.Count} fallidas.", "#2563EB");
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo verificar el CSV: {ex.Message}", "#DC2626");
        }
    }

    private void OnConfirm()
    {
        if (ValidRows.Count == 0)
        {
            SetStatus("No hay filas válidas para confirmar. Verifique primero el archivo.", "#D97706");
            return;
        }

        try
        {
            var options = new ImportOptions
            {
                IsReception = IsReception,
                AllowNewCategories = AllowNewCategories,
                SupplierId = IsReception ? SelectedSupplier?.Id : null,
                UserId = _userId
            };

            var result = CsvImportService.Confirm(DatabaseConfig.ConnectionString, ValidRows.ToList(), options);
            var message = $"Proceso completado: {result.Created} creados, {result.Updated} actualizados";
            if (result.PurchaseId.HasValue)
                message += $" · Compra #{result.PurchaseId} por ${result.Total:F2}";
            if (result.NewCategories > 0)
                message += $" · {result.NewCategories} categorías nuevas";
            if (result.NewSuppliers > 0)
                message += $" · {result.NewSuppliers} proveedores nuevos";

            ValidRows = new ObservableCollection<CsvImportRow>();
            FailedRows = new ObservableCollection<CsvImportRow>();
            ValidSummary = "Procesado";
            FailedSummary = "0 fallidas";
            EstimatedTotal = "$0.00";
            LoadSuppliers();
            NotifyRowState();
            SetStatus(message, "#16A34A");
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo confirmar: {ex.Message}", "#DC2626");
        }
    }

    private void OnExportFailed()
    {
        if (FailedRows.Count == 0)
        {
            SetStatus("No hay filas fallidas para exportar.", "#D97706");
            return;
        }

        try
        {
            var content = CsvImportService.BuildFailedReportCsv(FailedRows);
            var path = CsvImportService.WriteToExports($"fallidas-{DateTime.Now:yyyyMMdd-HHmmss}.csv", content);
            SetStatus($"Reporte de fallidas: {path}", "#16A34A");
            AppPaths.OpenInShell(path);
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo exportar: {ex.Message}", "#DC2626");
        }
    }

    private void OnTemplate()
    {
        try
        {
            var path = CsvImportService.WriteTemplate(IsReception);
            SetStatus($"Plantilla guardada: {path}", "#16A34A");
            AppPaths.OpenInShell(path);
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo crear la plantilla: {ex.Message}", "#DC2626");
        }
    }

    private void NotifyRowState()
    {
        OnPropertyChanged(nameof(HasValidRows));
        OnPropertyChanged(nameof(HasFailedRows));
    }

    private void SetStatus(string message, string color)
    {
        StatusMessage = message;
        StatusColor = color;
    }
}
