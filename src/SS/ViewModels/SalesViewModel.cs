using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Threading;
using SS.Data;
using SS.Models;
using SS.Services;

namespace SS.ViewModels;

public partial class SalesViewModel : ViewModelBase, IDisposable
{
    private readonly ProductRepository _productRepo;
    private readonly SaleRepository _saleRepo;
    private readonly CashSessionRepository _cashRepo;
    private readonly ClientRepository _clientRepo;
    private readonly PromotionRepository _promotionRepo;
    private readonly User _currentUser;
    private readonly ICameraService _cameraService;
    private readonly IBarcodeScannerService _barcodeScanner;
    private readonly MobileScannerService _mobileScanner;
    private string _lastScannedCode = "";
    private DateTime _lastScanTime = DateTime.MinValue;
    private CashSession? _openCashSession;
    private string? _pendingIdempotencyKey;
    private int _lastSaleId;

    [ObservableProperty]
    private ObservableCollection<CartItem> _cartItems = new();

    [ObservableProperty]
    private decimal _cartTotal;

    [ObservableProperty]
    private decimal _cartSubtotal;

    [ObservableProperty]
    private decimal _cartGrossSubtotal;

    [ObservableProperty]
    private decimal _cartDiscount;

    [ObservableProperty]
    private string _ivaRateInput = "0";

    [ObservableProperty]
    private int _cartCount;

    [ObservableProperty]
    private string _barcodeInput = "";

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private List<string> _productSuggestions = new();

    [ObservableProperty]
    private List<string> _barcodeSuggestions = new();

    [ObservableProperty]
    private string _lastSaleSummary = "Sin ventas aún";

    [ObservableProperty]
    private bool _isCameraActive;

    [ObservableProperty]
    private string _scanFeedback = "";

    [ObservableProperty]
    private string _scanFeedbackColor = "#2563EB";

    [ObservableProperty]
    private string _selectedPaymentMethod = "Efectivo";

    [ObservableProperty]
    private ObservableCollection<Client> _clients = new();

    [ObservableProperty]
    private Client? _selectedClient;

    [ObservableProperty]
    private ObservableCollection<Promotion> _activePromotions = new();

    [ObservableProperty]
    private string _discountInput = "0";

    [ObservableProperty]
    private string _cashReceivedInput = "";

    [ObservableProperty]
    private string _promotionSummary = "";

    [ObservableProperty]
    private decimal _changeAmount;

    public string[] PaymentMethods { get; } = new[] { "Efectivo", "Tarjeta", "Transferencia", "Crédito" };

    public bool HasCartItems => CartItems.Count > 0;
    public bool IsCartEmpty => CartItems.Count == 0;
    public bool HasOpenCashSession => _openCashSession != null;
    public bool IsCashClosed => _openCashSession == null;
    public bool CanCheckout => HasCartItems && HasOpenCashSession;
    public bool IsCashPayment => SelectedPaymentMethod == "Efectivo";
    public bool IsCreditPayment => SelectedPaymentMethod == "Crédito";
    public bool HasDiscount => CartDiscount > 0;
    public bool HasPromotionSummary => !string.IsNullOrWhiteSpace(PromotionSummary);
    public bool HasChange => ChangeAmount > 0;
    public string CashSessionStatus => _openCashSession == null
        ? "No hay caja abierta. Abra una caja para poder cobrar."
        : $"Caja abierta desde {_openCashSession.OpenedAtLabel} · Efectivo esperado: {_openCashSession.ExpectedCashLabel}";
    public string CartCountLabel => $"{CartCount} items";
    public string CheckoutLabel => $"COBRAR  ${CartTotal:F2}";
    public string DiscountLabel => $"-${CartDiscount:F2}";
    public string ChangeLabel => $"${ChangeAmount:F2}";
    public string CreditAvailableLabel => SelectedClient == null
        ? "Seleccione un cliente para venta al crédito"
        : $"Crédito disponible: {SelectedClient.CreditAvailableLabel}";
    public int LastSaleId => _lastSaleId;
    public decimal IvaRate => TryParseIvaRate(out var rate, out _) ? rate : 0m;
    public decimal IvaAmount => CartTotal - CartSubtotal;
    public string IvaRateLabel => $"IVA {IvaRate:0.##}%";

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private Avalonia.Media.Imaging.Bitmap? _cameraPreview;

    [ObservableProperty]
    private bool _isMobileScannerActive;

    [ObservableProperty]
    private Avalonia.Media.Imaging.Bitmap? _mobileQrBitmap;

    [ObservableProperty]
    private string _mobileUrl = "";

    [ObservableProperty]
    private List<string> _availableCameras = new();

    [ObservableProperty]
    private int _selectedCameraIndex;

    public event Action<bool>? ScannerToggled;
    public event Action? ClearCartRequested;
    public event Action? CheckoutRequested;

    public ICommand AddByBarcodeCommand { get; }
    public ICommand AddByNameCommand { get; }
    public ICommand RemoveFromCartCommand { get; }
    public ICommand IncreaseQtyCommand { get; }
    public ICommand DecreaseQtyCommand { get; }
    public ICommand CheckoutCommand { get; }
    public ICommand ClearCartCommand { get; }
    public ICommand ToggleCameraCommand { get; }
    public ICommand ToggleMobileScannerCommand { get; }
    public ICommand SetExactCashCommand { get; }

    public SalesViewModel(string connectionString, User currentUser, MobileScannerService mobileScanner)
    {
        _currentUser = currentUser;
        _productRepo = new ProductRepository(connectionString);
        _saleRepo = new SaleRepository(connectionString);
        _cashRepo = new CashSessionRepository(connectionString);
        _clientRepo = new ClientRepository(connectionString);
        _promotionRepo = new PromotionRepository(connectionString);
        _cameraService = new CameraService();
        _barcodeScanner = new BarcodeScannerService();
        _mobileScanner = mobileScanner;
        SelectedCameraIndex = 0;

        _cameraService.FrameAvailable += OnFrameAvailable;

        LoadData();

        AddByBarcodeCommand = new RelayCommand(OnAddByBarcode);
        AddByNameCommand = new RelayCommand(OnAddByName);
        RemoveFromCartCommand = new RelayCommand<CartItem>(OnRemoveFromCart);
        IncreaseQtyCommand = new RelayCommand<CartItem>(OnIncreaseQty);
        DecreaseQtyCommand = new RelayCommand<CartItem>(OnDecreaseQty);
        CheckoutCommand = new RelayCommand(OnCheckout, () => CanCheckout);
        ClearCartCommand = new RelayCommand(OnClearCart);
        ToggleCameraCommand = new RelayCommand(OnToggleCamera);
        ToggleMobileScannerCommand = new RelayCommand(OnToggleMobileScanner);
        SetExactCashCommand = new RelayCommand(() =>
            CashReceivedInput = CartTotal.ToString("0.00", CultureInfo.InvariantCulture));
    }

    public void LoadData()
    {
        var products = _productRepo.GetAll();

        ProductSuggestions = products
            .Select(p => p.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        BarcodeSuggestions = products
            .Where(p => !string.IsNullOrWhiteSpace(p.Barcode))
            .OrderBy(p => p.Barcode, StringComparer.Ordinal)
            .Select(p => $"{p.Barcode} — {p.Name}")
            .ToList();

        var selectedClientId = SelectedClient?.Id;
        Clients = _clientRepo.GetAll();
        if (selectedClientId.HasValue)
            SelectedClient = Clients.FirstOrDefault(c => c.Id == selectedClientId.Value);

        ActivePromotions = _promotionRepo.GetActiveForSales();

        var lastSale = _saleRepo.GetAll().FirstOrDefault();
        LastSaleSummary = lastSale == null ? "Sin ventas aún" : $"Venta #{lastSale.Id} · ${lastSale.Total:F2}";

        RefreshCashSession();
        UpdateCartTotals();
    }

    public void RefreshCashSession()
    {
        _openCashSession = _cashRepo.GetOpenSession(_currentUser.Id);
        OnPropertyChanged(nameof(HasOpenCashSession));
        OnPropertyChanged(nameof(IsCashClosed));
        OnPropertyChanged(nameof(CashSessionStatus));
        OnPropertyChanged(nameof(CanCheckout));
        if (CheckoutCommand is RelayCommand command)
            command.NotifyCanExecuteChanged();
    }

    public void AddProductToCartById(int productId)
    {
        var product = _productRepo.GetById(productId);
        if (product != null)
        {
            AddProductToCart(product);
        }
    }

    private void OnToggleMobileScanner()
    {
        if (_mobileScanner.IsRunning)
        {
            _mobileScanner.Stop();
            IsMobileScannerActive = false;
            MobileQrBitmap?.Dispose();
            MobileQrBitmap = null;
            ScannerToggled?.Invoke(false);
        }
        else
        {
            _mobileScanner.Mode = "sales";
            _mobileScanner.Start();
            IsMobileScannerActive = true;
            MobileUrl = _mobileScanner.Url ?? "";

            if (_mobileScanner.QrImageBytes != null)
            {
                using var stream = new MemoryStream(_mobileScanner.QrImageBytes);
                MobileQrBitmap = new Avalonia.Media.Imaging.Bitmap(stream);
            }

            ScannerToggled?.Invoke(true);
        }
    }

    private void OnFrameAvailable(byte[] frameData)
    {
        if (!IsCameraActive || IsScanning) return;

        IsScanning = true;

        try
        {
            var code = _barcodeScanner.ScanFrame(frameData, 1280, 720);

            if (!string.IsNullOrEmpty(code) && code != _lastScannedCode)
            {
                _lastScannedCode = code;
                _lastScanTime = DateTime.Now;

                Dispatcher.UIThread.Post(() =>
                {
                    BarcodeInput = code;

                    var product = _productRepo.GetByBarcode(code);
                    if (product != null)
                    {
                        AddProductToCart(product);
                        ScanFeedback = $"{product.Name} agregado";
                        ScanFeedbackColor = "#16A34A";
                    }
                    else
                    {
                        ScanFeedback = $"Código no encontrado: {code}";
                        ScanFeedbackColor = "#DC2626";
                    }
                });
            }
            else if (!string.IsNullOrEmpty(code) && code == _lastScannedCode)
            {
                if ((DateTime.Now - _lastScanTime).TotalSeconds > 3)
                {
                    _lastScannedCode = "";
                }
            }

            UpdateCameraPreview(frameData);
        }
        finally
        {
            IsScanning = false;
        }
    }

    private void UpdateCameraPreview(byte[] jpegBytes)
    {
        try
        {
            using var stream = new MemoryStream(jpegBytes);
            var bitmap = new Avalonia.Media.Imaging.Bitmap(stream);

            Dispatcher.UIThread.Post(() =>
            {
                var old = CameraPreview;
                CameraPreview = bitmap;
                old?.Dispose();
            });
        }
        catch
        {
        }
    }

    private void OnToggleCamera()
    {
        if (_cameraService.IsCapturing)
        {
            _cameraService.StopCapture();
            IsCameraActive = false;
            ScanFeedback = "";
            CameraPreview?.Dispose();
            CameraPreview = null;
        }
        else
        {
            var cameraIndex = SelectedCameraIndex;

            Task.Run(async () =>
            {
                if (AvailableCameras.Count == 0)
                {
                    var cameras = _cameraService.GetAvailableCameras().ToList();
                    cameraIndex = 0;

                    if (cameras.Count > 0)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            AvailableCameras = cameras;
                            SelectedCameraIndex = 0;
                        });
                    }
                }

                await _cameraService.StartCaptureAsync(cameraIndex);
                var isCapturing = _cameraService.IsCapturing;

                Dispatcher.UIThread.Post(() =>
                {
                    IsCameraActive = isCapturing;

                    if (!IsCameraActive)
                    {
                        ScanFeedback = "No se pudo acceder a la cámara";
                        ScanFeedbackColor = "#DC2626";
                    }
                });
            });
        }
    }

    private void OnAddByBarcode()
    {
        var raw = BarcodeInput?.Trim() ?? "";
        if (raw.Length == 0)
        {
            SetFeedback("Ingrese un código de barras", "#D97706");
            return;
        }

        var code = raw;
        var sepIndex = code.IndexOf('—');
        if (sepIndex > 0)
        {
            code = code.Substring(0, sepIndex).Trim();
        }

        var products = _productRepo.GetAll();
        var product = products.FirstOrDefault(p => p.Barcode == code)
                   ?? products.FirstOrDefault(p => p.Barcode.StartsWith(code, StringComparison.Ordinal));

        if (product == null)
        {
            SetFeedback($"Producto no encontrado: {code}", "#DC2626");
            return;
        }

        AddProductToCart(product);
        BarcodeInput = "";
    }

    private void OnAddByName()
    {
        var text = SearchText?.Trim() ?? "";
        if (text.Length == 0)
        {
            SetFeedback("Ingrese el nombre de un producto", "#D97706");
            return;
        }

        var products = _productRepo.GetAll();
        var product = products.FirstOrDefault(p => string.Equals(p.Name, text, StringComparison.OrdinalIgnoreCase))
                   ?? products.FirstOrDefault(p => p.Name.Contains(text, StringComparison.OrdinalIgnoreCase));

        if (product == null)
        {
            SetFeedback($"Producto no encontrado: {text}", "#DC2626");
            return;
        }

        AddProductToCart(product);
        SearchText = "";
    }

    public void SetFeedback(string message, string color = "#2563EB")
    {
        StatusMessage = message;
        StatusColor = color;
    }

    private void AddProductToCart(Product product)
    {
        if (product.Stock <= 0)
        {
            SetFeedback($"Sin stock disponible: {product.Name}", "#DC2626");
            return;
        }

        var existing = CartItems.FirstOrDefault(ci => ci.Product.Id == product.Id);
        if (existing != null)
        {
            if (existing.Quantity >= existing.Product.Stock)
            {
                SetFeedback($"Stock máximo de {product.Name} (disponible: {product.Stock})", "#DC2626");
                return;
            }
            existing.Quantity += 1;
        }
        else
        {
            CartItems.Add(new CartItem { Product = product, Quantity = 1 });
        }
        _pendingIdempotencyKey = null;
        UpdateCartTotals();
        SetFeedback($"{product.Name} agregado al carrito", "#16A34A");
    }

    private void OnRemoveFromCart(CartItem? item)
    {
        if (item == null) return;
        CartItems.Remove(item);
        _pendingIdempotencyKey = null;
        UpdateCartTotals();
    }

    private void OnIncreaseQty(CartItem? item)
    {
        if (item == null) return;
        if (item.Quantity >= item.Product.Stock)
        {
            SetFeedback($"Stock máximo de {item.ProductName} (disponible: {item.Product.Stock})", "#DC2626");
            return;
        }
        item.Quantity++;
        _pendingIdempotencyKey = null;
        UpdateCartTotals();
    }

    private void OnDecreaseQty(CartItem? item)
    {
        if (item == null) return;
        if (item.Quantity > 1)
        {
            item.Quantity--;
            _pendingIdempotencyKey = null;
            UpdateCartTotals();
        }
    }

    private void OnCheckout()
    {
        if (CartItems.Count == 0) return;

        if (!HasOpenCashSession)
        {
            SetFeedback("Abra una caja antes de cobrar.", "#D97706");
            return;
        }

        var sinStock = CartItems.FirstOrDefault(ci => ci.Product.Stock < ci.Quantity);
        if (sinStock != null)
        {
            SetFeedback($"Sin stock suficiente: {sinStock.Product.Name} (disponible: {sinStock.Product.Stock})", "#DC2626");
            return;
        }

        if (!TryParseIvaRate(out _, out var ivaError))
        {
            SetFeedback(ivaError!, "#DC2626");
            return;
        }

        if (!TryParseManualDiscount(out _, out var discountError))
        {
            SetFeedback(discountError!, "#DC2626");
            return;
        }

        if (IsCreditPayment)
        {
            if (SelectedClient == null)
            {
                SetFeedback("Seleccione un cliente para vender al crédito.", "#D97706");
                return;
            }
            if (SelectedClient.CreditAvailable < CartTotal)
            {
                SetFeedback($"Crédito insuficiente para {SelectedClient.Name}. Disponible: {SelectedClient.CreditAvailableLabel}", "#DC2626");
                return;
            }
        }

        if (IsCashPayment && !string.IsNullOrWhiteSpace(CashReceivedInput))
        {
            if (!InputValidator.TryParseMoney(CashReceivedInput, out var received, out var moneyError))
            {
                SetFeedback(moneyError, "#DC2626");
                return;
            }
            if (received < CartTotal)
            {
                SetFeedback($"El efectivo recibido (${received:F2}) no alcanza para cubrir el total (${CartTotal:F2}).", "#DC2626");
                return;
            }
        }

        CheckoutRequested?.Invoke();
    }

    public void ConfirmCheckout()
    {
        if (CartItems.Count == 0) return;

        var lines = CartItems
            .Select(ci => new SaleRepository.SaleLine(ci.Product.Id, ci.Quantity, ci.Price))
            .ToList();

        try
        {
            var session = _cashRepo.GetOpenSession(_currentUser.Id);
            if (session == null)
            {
                SetFeedback("Abra una caja antes de cobrar.", "#D97706");
                return;
            }

            if (!TryParseIvaRate(out var ivaRate, out var ivaError))
            {
                SetFeedback(ivaError!, "#DC2626");
                return;
            }

            if (!TryParseManualDiscount(out var manualDiscount, out var discountError))
            {
                SetFeedback(discountError!, "#DC2626");
                return;
            }

            decimal? cashReceived = null;
            if (IsCashPayment && !string.IsNullOrWhiteSpace(CashReceivedInput))
            {
                if (!InputValidator.TryParseMoney(CashReceivedInput, out var received, out var moneyError))
                {
                    SetFeedback(moneyError, "#DC2626");
                    return;
                }
                cashReceived = received;
            }

            _pendingIdempotencyKey ??= Guid.NewGuid().ToString("N");

            var result = _saleRepo.RegisterSale(new SaleRepository.SaleRequest(
                _currentUser.Id,
                session.Id,
                SelectedPaymentMethod,
                ivaRate,
                lines,
                SelectedClient?.Id,
                manualDiscount,
                cashReceived,
                _pendingIdempotencyKey));

            _pendingIdempotencyKey = null;
            _lastSaleId = result.SaleId;
            OnPropertyChanged(nameof(LastSaleId));

            foreach (var ci in CartItems)
                ci.Product.Stock -= ci.Quantity;

            LastSaleSummary = $"Venta #{result.SaleId} · ${result.Total:F2}";
            ClearCart();
            LoadData();
            RefreshCashSession();

            var message = $"Venta #{result.SaleId} completada - Total: ${result.Total:F2}";
            if (result.Change > 0)
                message += $" · Vuelto: ${result.Change:F2}";
            SetFeedback(message, "#16A34A");
        }
        catch (Exception ex)
        {
            SetFeedback($"No se pudo cobrar: {ex.Message}", "#DC2626");
        }
    }

    private void OnClearCart()
    {
        ClearCartRequested?.Invoke();
    }

    public void ConfirmClearCart()
    {
        ClearCart();
    }

    private void ClearCart()
    {
        CartItems.Clear();
        _pendingIdempotencyKey = null;
        UpdateCartTotals();
        StatusMessage = "";
        StatusColor = "#2563EB";
    }

    private void UpdateCartTotals()
    {
        var lines = CartItems.Select(ci => new SaleLineInput
        {
            ProductId = ci.Product.Id,
            Name = ci.Product.Name,
            CategoryId = ci.Product.CategoryId,
            Quantity = ci.Quantity,
            UnitPrice = ci.Price,
            Cost = ci.Product.Cost,
            Stock = ci.Product.Stock
        }).ToList();

        var promos = ActivePromotions.Select(p => new PromotionRule
        {
            Id = p.Id,
            Name = p.Name,
            Kind = p.Kind,
            Value = p.Value,
            ProductId = p.ProductId,
            CategoryId = p.CategoryId
        }).ToList();

        var manual = decimal.TryParse((DiscountInput ?? "").Trim().Replace(',', '.'),
            NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed : 0m;

        var calc = SaleCalculator.Compute(lines, promos, manual, IvaRate);

        CartGrossSubtotal = calc.GrossSubtotal;
        CartDiscount = calc.Discount;
        CartSubtotal = calc.Subtotal;
        CartTotal = calc.Total;
        CartCount = CartItems.Sum(ci => ci.Quantity);
        PromotionSummary = calc.PromotionSummary;

        UpdateChangeAmount();

        OnPropertyChanged(nameof(HasCartItems));
        OnPropertyChanged(nameof(IsCartEmpty));
        OnPropertyChanged(nameof(CartCountLabel));
        OnPropertyChanged(nameof(CheckoutLabel));
        OnPropertyChanged(nameof(IvaAmount));
        OnPropertyChanged(nameof(IvaRate));
        OnPropertyChanged(nameof(IvaRateLabel));
        OnPropertyChanged(nameof(HasDiscount));
        OnPropertyChanged(nameof(DiscountLabel));
        OnPropertyChanged(nameof(PromotionSummary));
        OnPropertyChanged(nameof(HasPromotionSummary));
        OnPropertyChanged(nameof(CanCheckout));
        OnPropertyChanged(nameof(IsCashPayment));
        OnPropertyChanged(nameof(IsCreditPayment));
        OnPropertyChanged(nameof(CreditAvailableLabel));
        if (CheckoutCommand is RelayCommand command)
            command.NotifyCanExecuteChanged();
    }

    private void UpdateChangeAmount()
    {
        var change = 0m;
        if (IsCashPayment && !string.IsNullOrWhiteSpace(CashReceivedInput))
        {
            var raw = CashReceivedInput.Trim().Replace(',', '.');
            if (decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var received)
                && received >= CartTotal)
            {
                change = received - CartTotal;
            }
        }
        ChangeAmount = change;
        OnPropertyChanged(nameof(ChangeAmount));
        OnPropertyChanged(nameof(HasChange));
        OnPropertyChanged(nameof(ChangeLabel));
    }

    partial void OnIvaRateInputChanged(string value)
    {
        UpdateCartTotals();
    }

    partial void OnDiscountInputChanged(string value)
    {
        UpdateCartTotals();
    }

    partial void OnCashReceivedInputChanged(string value)
    {
        UpdateChangeAmount();
    }

    partial void OnSelectedPaymentMethodChanged(string value)
    {
        OnPropertyChanged(nameof(IsCashPayment));
        OnPropertyChanged(nameof(IsCreditPayment));
        UpdateCartTotals();
    }

    partial void OnSelectedClientChanged(Client? value)
    {
        OnPropertyChanged(nameof(CreditAvailableLabel));
    }

    private bool TryParseIvaRate(out decimal rate, out string? error)
    {
        error = null;
        var raw = (IvaRateInput ?? "").Trim().Replace(',', '.');

        if (raw.Length == 0)
        {
            rate = 0m;
            return true;
        }

        if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out rate))
        {
            error = "La tasa de IVA debe ser un número (ej: 15 o 0).";
            return false;
        }

        if (rate < 0 || rate > 100)
        {
            error = "La tasa de IVA debe estar entre 0 y 100.";
            return false;
        }

        return true;
    }

    private bool TryParseManualDiscount(out decimal discount, out string? error)
    {
        error = null;
        var raw = (DiscountInput ?? "").Trim().Replace(',', '.');
        if (raw.Length == 0)
        {
            discount = 0m;
            return true;
        }
        if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out discount))
        {
            error = "El descuento debe ser un número válido (ej: 10.00).";
            return false;
        }
        if (discount < 0)
        {
            error = "El descuento no puede ser negativo.";
            return false;
        }
        return true;
    }

    public void Dispose()
    {
        _cameraService.FrameAvailable -= OnFrameAvailable;
        _cameraService.StopCapture();
        _cameraService.Dispose();
        CameraPreview?.Dispose();
        CameraPreview = null;
        MobileQrBitmap?.Dispose();
        MobileQrBitmap = null;
    }
}
