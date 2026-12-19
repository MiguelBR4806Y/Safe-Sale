using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using SS.Data;
using SS.Models;
using SS.Services;

namespace SS.ViewModels;

public partial class RecordsViewModel : ViewModelBase
{
    private readonly SaleRepository _saleRepo;
    private readonly int _userId;
    private readonly bool _isAdmin;

    [ObservableProperty]
    private ObservableCollection<Sale> _sales = new();

    [ObservableProperty]
    private decimal _totalSales;

    [ObservableProperty]
    private DateTimeOffset? _filterFrom = DateTimeOffset.Now.AddDays(-30);

    [ObservableProperty]
    private DateTimeOffset? _filterTo = DateTimeOffset.Now;

    [ObservableProperty]
    private int _totalTransactions;

    [ObservableProperty]
    private Sale? _selectedSale;

    [ObservableProperty]
    private ObservableCollection<SaleItem> _selectedSaleItems = new();

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public bool HasSelectedSale => SelectedSale != null;
    public bool CanAnnulSelected => _isAdmin && SelectedSale != null && !SelectedSale.IsAnulada;
    public string SelectedSaleTitle => SelectedSale == null ? "" : $"Venta #{SelectedSale.Id}";
    public string SelectedCashierLabel => SelectedSale == null ? "" : $"Cajero: {SelectedSale.UserName}";
    public string SelectedClientLabel => SelectedSale == null || string.IsNullOrWhiteSpace(SelectedSale.ClientName)
        ? "Cliente: Consumidor final"
        : $"Cliente: {SelectedSale.ClientName}";
    public string SelectedPaymentLabel => SelectedSale == null ? "" : $"Pago: {SelectedSale.PaymentMethod}";
    public string SelectedStatusLabel => SelectedSale?.EstadoLabel ?? "";
    public string SelectedStatusColor => SelectedSale?.EstadoColor ?? "#2563EB";
    public bool SelectedIsAnulada => SelectedSale?.IsAnulada ?? false;
    public string SelectedAnnulledLabel => SelectedSale == null || !SelectedSale.IsAnulada
        ? ""
        : $"Anulada el {SelectedSale.AnuladaEn:dd/MM/yyyy HH:mm}. Motivo: {SelectedSale.MotivoAnulacion}";
    public decimal SelectedSubtotal => SelectedSale?.Subtotal ?? 0m;
    public decimal SelectedDiscount => SelectedSale?.Discount ?? 0m;
    public decimal SelectedIvaAmount => SelectedSale?.IvaAmount ?? 0m;
    public decimal SelectedIvaRate => SelectedSale?.IvaRate ?? 0m;
    public decimal SelectedTotal => SelectedSale?.Total ?? 0m;
    public string SelectedIvaLabel => $"IVA {SelectedIvaRate:0.##}%";
    public string SelectedCashReceivedLabel => SelectedSale?.CashReceived.HasValue == true
        ? $"Efectivo recibido: ${SelectedSale.CashReceived.Value:F2}"
        : "";
    public string SelectedChangeLabel => SelectedSale?.ChangeAmount.HasValue == true && SelectedSale.ChangeAmount.Value > 0
        ? $"Vuelto: ${SelectedSale.ChangeAmount.Value:F2}"
        : "";

    public ICommand FilterCommand { get; }
    public ICommand GenerateInvoiceCommand { get; }
    public ICommand ExportCsvCommand { get; }
    public ICommand AnnulSaleCommand { get; }

    private bool _hasCustomFilter;
    private bool _syncingFilter;

    public event Action<Sale>? AnnulRequested;

    public RecordsViewModel(string connectionString, User currentUser)
    {
        _saleRepo = new SaleRepository(connectionString);
        _userId = currentUser.Id;
        _isAdmin = currentUser.Role == "admin";

        FilterCommand = new RelayCommand(LoadData);
        GenerateInvoiceCommand = new RelayCommand(OnGenerateInvoice, () => SelectedSale != null);
        ExportCsvCommand = new RelayCommand(OnExportCsv);
        AnnulSaleCommand = new RelayCommand(OnAnnulSale, () => CanAnnulSelected);

        LoadData();
    }

    partial void OnSelectedSaleChanged(Sale? value)
    {
        SelectedSaleItems = value == null
            ? new ObservableCollection<SaleItem>()
            : _saleRepo.GetItems(value.Id);

        OnPropertyChanged(nameof(HasSelectedSale));
        OnPropertyChanged(nameof(CanAnnulSelected));
        OnPropertyChanged(nameof(SelectedSaleTitle));
        OnPropertyChanged(nameof(SelectedCashierLabel));
        OnPropertyChanged(nameof(SelectedClientLabel));
        OnPropertyChanged(nameof(SelectedPaymentLabel));
        OnPropertyChanged(nameof(SelectedStatusLabel));
        OnPropertyChanged(nameof(SelectedStatusColor));
        OnPropertyChanged(nameof(SelectedIsAnulada));
        OnPropertyChanged(nameof(SelectedAnnulledLabel));
        OnPropertyChanged(nameof(SelectedSubtotal));
        OnPropertyChanged(nameof(SelectedDiscount));
        OnPropertyChanged(nameof(SelectedIvaAmount));
        OnPropertyChanged(nameof(SelectedIvaRate));
        OnPropertyChanged(nameof(SelectedTotal));
        OnPropertyChanged(nameof(SelectedIvaLabel));
        OnPropertyChanged(nameof(SelectedCashReceivedLabel));
        OnPropertyChanged(nameof(SelectedChangeLabel));

        if (GenerateInvoiceCommand is RelayCommand invoiceCommand)
            invoiceCommand.NotifyCanExecuteChanged();
        if (AnnulSaleCommand is RelayCommand annulCommand)
            annulCommand.NotifyCanExecuteChanged();
    }

    partial void OnFilterFromChanged(DateTimeOffset? value)
    {
        if (!_syncingFilter) _hasCustomFilter = true;
    }

    partial void OnFilterToChanged(DateTimeOffset? value)
    {
        if (!_syncingFilter) _hasCustomFilter = true;
    }

    public void LoadData()
    {
        if (!_hasCustomFilter)
        {
            _syncingFilter = true;
            FilterFrom = DateTimeOffset.Now.AddDays(-30);
            FilterTo = DateTimeOffset.Now;
            _syncingFilter = false;
        }

        var from = (FilterFrom?.DateTime ?? DateTime.Today.AddDays(-30)).Date;
        var to = (FilterTo?.DateTime ?? DateTime.Today).Date.AddDays(1).AddSeconds(-1);

        var selectedId = SelectedSale?.Id;
        SelectedSale = null;
        Sales = _saleRepo.GetByDateRange(from, to);
        TotalSales = _saleRepo.GetTotalByDateRange(from, to);
        TotalTransactions = Sales.Count;

        if (selectedId.HasValue)
            SelectedSale = Sales.FirstOrDefault(s => s.Id == selectedId.Value);
    }

    private void OnAnnulSale()
    {
        if (SelectedSale == null || !CanAnnulSelected) return;
        AnnulRequested?.Invoke(SelectedSale);
    }

    public void ConfirmAnnul(Sale sale, string reason)
    {
        try
        {
            _saleRepo.AnnulSale(sale.Id, _userId, reason);
            StatusMessage = $"Venta #{sale.Id} anulada correctamente.";
            StatusColor = "#16A34A";
            SelectedSale = null;
            LoadData();
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
            StatusColor = "#DC2626";
        }
    }

    private void OnGenerateInvoice()
    {
        if (SelectedSale == null) return;
        try
        {
            var path = PdfService.GenerateInvoice(DatabaseConfig.ConnectionString, SelectedSale.Id);
            StatusMessage = $"Factura generada: {path}";
            StatusColor = "#16A34A";
            AppPaths.OpenInShell(path);
        }
        catch (Exception ex)
        {
            StatusMessage = $"No se pudo generar la factura: {ex.Message}";
            StatusColor = "#DC2626";
        }
    }

    private void OnExportCsv()
    {
        try
        {
            var content = CsvImportService.BuildSalesCsv(Sales);
            var fileName = $"ventas-{DateTime.Now:yyyyMMdd-HHmmss}.csv";
            var path = CsvImportService.WriteToExports(fileName, content);
            StatusMessage = $"CSV exportado: {path}";
            StatusColor = "#16A34A";
        }
        catch (Exception ex)
        {
            StatusMessage = $"No se pudo exportar: {ex.Message}";
            StatusColor = "#DC2626";
        }
    }
}
