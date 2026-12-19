using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SS.Data;
using SS.Models;
using SS.Services;

namespace SS.ViewModels;

public partial class AccountingViewModel : ViewModelBase
{
    private readonly ReportRepository _reportRepo;
    private readonly ExpenseRepository _expenseRepo;

    [ObservableProperty]
    private DateTimeOffset? _fromDate = new DateTimeOffset(new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1));

    [ObservableProperty]
    private DateTimeOffset? _toDate = DateTimeOffset.Now;

    [ObservableProperty]
    private AccountingSummary _summary = new();

    [ObservableProperty]
    private ObservableCollection<SeriesPoint> _series = new();

    [ObservableProperty]
    private ObservableCollection<MarginRow> _margins = new();

    [ObservableProperty]
    private ObservableCollection<ExpenseCategorySummary> _expenseCategories = new();

    [ObservableProperty]
    private ObservableCollection<SaleRepository.PaymentMethodSummary> _paymentBreakdown = new();

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    [ObservableProperty]
    private string _periodLabel = "";

    public ICommand RefreshCommand { get; }
    public ICommand ExportCommand { get; }

    public AccountingViewModel(string connectionString, User user)
    {
        _reportRepo = new ReportRepository(connectionString);
        _expenseRepo = new ExpenseRepository(connectionString);

        RefreshCommand = new RelayCommand(LoadData);
        ExportCommand = new RelayCommand(OnExport);

        LoadData();
    }

    public void LoadData()
    {
        var from = (FromDate?.DateTime ?? new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1)).Date;
        var to = (ToDate?.DateTime ?? DateTime.Today).Date.AddDays(1).AddSeconds(-1);
        if (to < from) to = from.AddDays(1).AddSeconds(-1);

        Summary = _reportRepo.GetAccountingSummary(from, to);
        var monthly = (to - from).TotalDays > 62;
        Series = _reportRepo.GetSeries(from, to, monthly);
        Margins = _reportRepo.GetMargins(from, to);
        ExpenseCategories = _expenseRepo.GetByCategory(from, to);
        PaymentBreakdown = _reportRepo.GetPaymentBreakdown(from, to);
        PeriodLabel = $"Periodo: {from:dd/MM/yyyy} al {to:dd/MM/yyyy}";
    }

    private void OnExport()
    {
        try
        {
            var content = CsvImportService.BuildAccountingCsv(Summary, ExpenseCategories);
            var path = CsvImportService.WriteToExports(
                $"contabilidad-{DateTime.Now:yyyyMMdd-HHmmss}.csv", content);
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
