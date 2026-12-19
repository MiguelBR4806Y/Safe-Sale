using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Input;
using SS.Data;
using SS.Models;
using SS.Services;

namespace SS.ViewModels;

public partial class MainViewModel : ViewModelBase, IDisposable
{
    private readonly DashboardViewModel _dashboardViewModel;
    private readonly InventoryViewModel _inventoryViewModel;
    private readonly SalesViewModel _salesViewModel;
    private readonly CashSessionViewModel _cashSessionViewModel;
    private readonly RecordsViewModel _recordsViewModel;
    private readonly ClientsViewModel _clientsViewModel;
    private readonly PromotionsViewModel _promotionsViewModel;
    private readonly SuppliersViewModel _suppliersViewModel;
    private readonly ExpensesViewModel _expensesViewModel;
    private readonly PurchasesViewModel _purchasesViewModel;
    private readonly AccountingViewModel _accountingViewModel;
    private readonly EmployeesViewModel _employeesViewModel;
    private readonly ImportViewModel _importViewModel;
    private readonly LabelsViewModel _labelsViewModel;
    private readonly ActivityViewModel _activityViewModel;
    private readonly MovementsViewModel _movementsViewModel;
    private readonly UsersViewModel _usersViewModel;
    private readonly AiViewModel _aiViewModel;
    private readonly AboutViewModel _aboutViewModel;
    private readonly MobileScannerService _sharedScanner;
    private readonly Timer _pollTimer;

    [ObservableProperty]
    private ViewModelBase _currentViewModel;

    [ObservableProperty]
    private string _currentViewTitle = "Dashboard";

    [ObservableProperty]
    private User _currentUser;

    public string CurrentUsername => CurrentUser?.Username ?? "";
    public string CurrentRole => CurrentUser?.Role == "admin" ? "Administrador" : "Cajero";
    public bool IsAdmin => CurrentUser?.Role == "admin";
    public string AppVersionLabel =>
        $"v{Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.1.0"}";

    public bool ShowSalesModule => IsAdmin || HasModule("ventas");
    public bool ShowAccountingModule => IsAdmin || HasModule("contabilidad");
    public bool ShowHrModule => IsAdmin || HasModule("rrhh");
    public bool ShowAdminOnly => IsAdmin;
    public string ThemeToggleLabel => ThemeService.IsDark ? "Modo claro" : "Modo oscuro";

    public ICommand NavigateDashboardCommand { get; }
    public ICommand NavigateInventoryCommand { get; }
    public ICommand NavigateSalesCommand { get; }
    public ICommand NavigateCashCommand { get; }
    public ICommand NavigateRecordsCommand { get; }
    public ICommand NavigateClientsCommand { get; }
    public ICommand NavigatePromotionsCommand { get; }
    public ICommand NavigateSuppliersCommand { get; }
    public ICommand NavigatePurchasesCommand { get; }
    public ICommand NavigateExpensesCommand { get; }
    public ICommand NavigateAccountingCommand { get; }
    public ICommand NavigateEmployeesCommand { get; }
    public ICommand NavigateImportCommand { get; }
    public ICommand NavigateLabelsCommand { get; }
    public ICommand NavigateActivityCommand { get; }
    public ICommand NavigateMovementsCommand { get; }
    public ICommand NavigateUsersCommand { get; }
    public ICommand NavigateAiCommand { get; }
    public ICommand NavigateAboutCommand { get; }
    public ICommand ToggleThemeCommand { get; }
    public ICommand LogoutCommand { get; }

    public event Action? LogoutRequested;

    public MainViewModel(User user)
    {
        CurrentUser = user;

        var connectionString = DatabaseConfig.ConnectionString;

        _sharedScanner = new MobileScannerService(connectionString);

        _dashboardViewModel = new DashboardViewModel(connectionString);
        _inventoryViewModel = new InventoryViewModel(connectionString, _sharedScanner, IsAdmin);
        _salesViewModel = new SalesViewModel(connectionString, user, _sharedScanner);
        _cashSessionViewModel = new CashSessionViewModel(connectionString, user);
        _recordsViewModel = new RecordsViewModel(connectionString, user);
        _clientsViewModel = new ClientsViewModel(connectionString, user);
        _promotionsViewModel = new PromotionsViewModel(connectionString);
        _suppliersViewModel = new SuppliersViewModel(connectionString);
        _expensesViewModel = new ExpensesViewModel(connectionString, user);
        _purchasesViewModel = new PurchasesViewModel(connectionString, user);
        _accountingViewModel = new AccountingViewModel(connectionString, user);
        _employeesViewModel = new EmployeesViewModel(connectionString, user);
        _importViewModel = new ImportViewModel(connectionString, user);
        _labelsViewModel = new LabelsViewModel(connectionString);
        _activityViewModel = new ActivityViewModel(connectionString);
        _movementsViewModel = new MovementsViewModel(connectionString);
        _usersViewModel = new UsersViewModel(connectionString);
        _aiViewModel = new AiViewModel(connectionString);
        _aboutViewModel = new AboutViewModel();

        _inventoryViewModel.AddToCartRequested += OnAddToCartFromInventory;
        _inventoryViewModel.AddMultipleToCartRequested += OnAddMultipleToCartFromInventory;
        _inventoryViewModel.ScannerToggled += OnScannerToggled;
        _salesViewModel.ScannerToggled += OnScannerToggled;

        _pollTimer = new Timer(_ => PollBarcodes(), null, Timeout.Infinite, Timeout.Infinite);

        NavigateDashboardCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _dashboardViewModel;
            _dashboardViewModel.LoadData();
            CurrentViewTitle = "Dashboard";
        });

        NavigateInventoryCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _inventoryViewModel;
            _inventoryViewModel.LoadData();
            _sharedScanner.Mode = "inventory";
            CurrentViewTitle = "Inventario";
        });

        NavigateSalesCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _salesViewModel;
            _salesViewModel.LoadData();
            _sharedScanner.Mode = "sales";
            CurrentViewTitle = "Ventas";
        });

        NavigateRecordsCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _recordsViewModel;
            _recordsViewModel.LoadData();
            CurrentViewTitle = "Registros";
        });

        NavigateCashCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _cashSessionViewModel;
            _cashSessionViewModel.LoadData();
            CurrentViewTitle = "Caja";
        });

        NavigateClientsCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _clientsViewModel;
            _clientsViewModel.LoadData();
            CurrentViewTitle = "Clientes";
        });

        NavigatePromotionsCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _promotionsViewModel;
            _promotionsViewModel.LoadData();
            CurrentViewTitle = "Promociones";
        });

        NavigateSuppliersCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _suppliersViewModel;
            _suppliersViewModel.LoadData();
            CurrentViewTitle = "Proveedores";
        });

        NavigatePurchasesCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _purchasesViewModel;
            _purchasesViewModel.LoadData();
            CurrentViewTitle = "Compras";
        });

        NavigateExpensesCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _expensesViewModel;
            _expensesViewModel.LoadData();
            CurrentViewTitle = "Gastos";
        });

        NavigateAccountingCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _accountingViewModel;
            _accountingViewModel.LoadData();
            CurrentViewTitle = "Contabilidad";
        });

        NavigateEmployeesCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _employeesViewModel;
            _employeesViewModel.LoadData();
            CurrentViewTitle = "Empleados y Nómina";
        });

        NavigateImportCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _importViewModel;
            CurrentViewTitle = "Importar / Recepción";
        });

        NavigateLabelsCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _labelsViewModel;
            _labelsViewModel.LoadData();
            CurrentViewTitle = "Etiquetas";
        });

        NavigateActivityCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _activityViewModel;
            _activityViewModel.LoadData();
            CurrentViewTitle = "Actividad";
        });

        NavigateMovementsCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _movementsViewModel;
            _movementsViewModel.LoadData();
            CurrentViewTitle = "Movimientos";
        });

        NavigateUsersCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _usersViewModel;
            _usersViewModel.LoadData();
            CurrentViewTitle = "Usuarios";
        });

        NavigateAiCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _aiViewModel;
            _aiViewModel.LoadData();
            CurrentViewTitle = "Asistente IA";
        });

        NavigateAboutCommand = new RelayCommand(() =>
        {
            CurrentViewModel = _aboutViewModel;
            CurrentViewTitle = "Acerca de";
        });

        ToggleThemeCommand = new RelayCommand(OnToggleTheme);

        LogoutCommand = new RelayCommand(() =>
        {
            LogoutRequested?.Invoke();
        });

        CurrentViewModel = _dashboardViewModel;
    }

    private void OnToggleTheme()
    {
        ThemeService.Toggle();
        OnPropertyChanged(nameof(ThemeToggleLabel));
    }

    private bool HasModule(string module)
    {
        var modules = CurrentUser?.Modules ?? "";
        return modules.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(m => string.Equals(m, module, StringComparison.OrdinalIgnoreCase));
    }

    private void PollBarcodes()
    {
        if (!_sharedScanner.IsRunning) return;

        while (_sharedScanner.HasBarcodes())
        {
            var code = _sharedScanner.DequeueBarcode();
            if (string.IsNullOrEmpty(code)) continue;

            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (code.StartsWith("ADD:"))
                {
                    _inventoryViewModel.HandleMobileAddProduct(code.Substring(4));
                    return;
                }

                if (code.StartsWith("SALES:"))
                {
                    var barcode = code.Substring(6);
                    var product = _inventoryViewModel.FindProductByBarcode(barcode);
                    if (product != null)
                    {
                        _salesViewModel.AddProductToCartById(product.Id);
                    }
                    else
                    {
                        _salesViewModel.SetFeedback($"Producto no encontrado: {barcode}. Agrégalo desde Inventario.", "#DC2626");
                    }
                    return;
                }

                var product2 = _inventoryViewModel.FindProductByBarcode(code);
                if (product2 != null)
                {
                    if (_sharedScanner.Mode == "sales")
                    {
                        _salesViewModel.AddProductToCartById(product2.Id);
                    }
                    else
                    {
                        _inventoryViewModel.MobileScanFeedback = $"{product2.Name} encontrado (Stock: {product2.Stock})";
                        _inventoryViewModel.MobileScanFeedbackColor = "#16A34A";
                    }
                }
                else
                {
                    if (_sharedScanner.Mode == "sales")
                    {
                        _salesViewModel.SetFeedback($"Producto no encontrado: {code}. Agrégalo desde Inventario.", "#DC2626");
                    }
                    else
                    {
                        _inventoryViewModel.MobileScanFeedback = $"Código nuevo: {code}. Completa los datos en tu teléfono.";
                        _inventoryViewModel.MobileScanFeedbackColor = "#D97706";
                    }
                }
            });
        }
    }

    private void OnAddToCartFromInventory(int productId)
    {
        _salesViewModel.AddProductToCartById(productId);
        CurrentViewModel = _salesViewModel;
        _sharedScanner.Mode = "sales";
        CurrentViewTitle = "Ventas";
    }

    private void OnAddMultipleToCartFromInventory(System.Collections.Generic.List<int> productIds)
    {
        foreach (var id in productIds)
        {
            _salesViewModel.AddProductToCartById(id);
        }
        _inventoryViewModel.MobileScanFeedback = $"{productIds.Count} productos agregados al carrito";
        _inventoryViewModel.MobileScanFeedbackColor = "#16A34A";
    }

    private void OnScannerToggled(bool active)
    {
        if (active)
            _pollTimer.Change(TimeSpan.Zero, TimeSpan.FromMilliseconds(300));
        else
            _pollTimer.Change(Timeout.Infinite, Timeout.Infinite);
    }

    public void Dispose()
    {
        _pollTimer.Dispose();
        _sharedScanner.Stop();
        _sharedScanner.Dispose();
    }
}
