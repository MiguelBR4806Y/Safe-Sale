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

public partial class PurchaseDraftLine : ObservableObject
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal Subtotal => Quantity * UnitCost;
    public string UnitCostLabel => $"${UnitCost:F2}";
    public string SubtotalLabel => $"${Subtotal:F2}";
}

public partial class PurchasesViewModel : ViewModelBase
{
    private readonly PurchaseRepository _repo;
    private readonly ProductRepository _productRepo;
    private readonly SupplierRepository _supplierRepo;
    private readonly int _userId;

    [ObservableProperty]
    private ObservableCollection<Purchase> _purchases = new();

    [ObservableProperty]
    private Purchase? _selectedPurchase;

    [ObservableProperty]
    private ObservableCollection<PurchaseItem> _purchaseItems = new();

    [ObservableProperty]
    private ObservableCollection<Product> _products = new();

    [ObservableProperty]
    private ObservableCollection<Supplier> _suppliers = new();

    [ObservableProperty]
    private Supplier? _selectedSupplier;

    [ObservableProperty]
    private Product? _selectedProduct;

    [ObservableProperty]
    private string _quantityInput = "1";

    [ObservableProperty]
    private string _unitCostInput = "";

    [ObservableProperty]
    private ObservableCollection<PurchaseDraftLine> _draftLines = new();

    [ObservableProperty]
    private string _draftTotalLabel = "$0.00";

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public bool HasSelectedPurchase => SelectedPurchase != null;
    public bool CanAnnulSelected => SelectedPurchase != null && !SelectedPurchase.IsAnulada;
    public string SelectedPurchaseTitle => SelectedPurchase == null ? "" : $"Compra #{SelectedPurchase.Id}";

    public ICommand AddLineCommand { get; }
    public ICommand RemoveDraftLineCommand { get; }
    public ICommand RegisterCommand { get; }
    public ICommand NewDraftCommand { get; }
    public ICommand AnnulCommand { get; }
    public ICommand RefreshCommand { get; }

    public event Action<Purchase>? AnnulRequested;

    public PurchasesViewModel(string connectionString, User user)
    {
        _repo = new PurchaseRepository(connectionString);
        _productRepo = new ProductRepository(connectionString);
        _supplierRepo = new SupplierRepository(connectionString);
        _userId = user.Id;

        AddLineCommand = new RelayCommand(OnAddLine);
        RemoveDraftLineCommand = new RelayCommand<PurchaseDraftLine>(OnRemoveDraftLine);
        RegisterCommand = new RelayCommand(OnRegister);
        NewDraftCommand = new RelayCommand(OnNewDraft);
        AnnulCommand = new RelayCommand(() => { if (SelectedPurchase != null) AnnulRequested?.Invoke(SelectedPurchase); }, () => CanAnnulSelected);
        RefreshCommand = new RelayCommand(LoadData);

        LoadData();
    }

    public void LoadData()
    {
        var selectedId = SelectedPurchase?.Id;
        Purchases = _repo.GetAll();
        Products = _productRepo.GetAll();
        Suppliers = _supplierRepo.GetAll();
        if (selectedId.HasValue)
            SelectedPurchase = Purchases.FirstOrDefault(p => p.Id == selectedId.Value);
    }

    partial void OnSelectedPurchaseChanged(Purchase? value)
    {
        PurchaseItems = value == null
            ? new ObservableCollection<PurchaseItem>()
            : _repo.GetItems(value.Id);
        OnPropertyChanged(nameof(HasSelectedPurchase));
        OnPropertyChanged(nameof(CanAnnulSelected));
        OnPropertyChanged(nameof(SelectedPurchaseTitle));
        if (AnnulCommand is RelayCommand command)
            command.NotifyCanExecuteChanged();
    }

    private void OnAddLine()
    {
        if (SelectedProduct == null)
        {
            SetStatus("Seleccione un producto.", "#D97706");
            return;
        }
        if (!int.TryParse((QuantityInput ?? "").Trim(), out var qty) || qty <= 0)
        {
            SetStatus("La cantidad debe ser un entero mayor a 0.", "#DC2626");
            return;
        }
        if (!InputValidator.TryParseMoney(UnitCostInput, out var cost, out var costError) || cost <= 0)
        {
            SetStatus(costError == "" ? "El costo unitario debe ser mayor a 0." : costError, "#DC2626");
            return;
        }

        DraftLines.Add(new PurchaseDraftLine
        {
            ProductId = SelectedProduct.Id,
            ProductName = SelectedProduct.Name,
            Quantity = qty,
            UnitCost = cost
        });
        UpdateDraftTotal();
        QuantityInput = "1";
        UnitCostInput = "";
        SetStatus("Línea agregada a la compra.", "#16A34A");
    }

    private void OnRemoveDraftLine(PurchaseDraftLine? line)
    {
        if (line == null) return;
        DraftLines.Remove(line);
        UpdateDraftTotal();
    }

    private void UpdateDraftTotal()
    {
        DraftTotalLabel = $"${DraftLines.Sum(l => l.Subtotal):F2}";
    }

    private void OnNewDraft()
    {
        DraftLines.Clear();
        UpdateDraftTotal();
        SelectedSupplier = null;
        SelectedProduct = null;
        QuantityInput = "1";
        UnitCostInput = "";
        StatusMessage = "";
    }

    private void OnRegister()
    {
        if (DraftLines.Count == 0)
        {
            SetStatus("Agregue al menos un producto a la compra.", "#D97706");
            return;
        }

        try
        {
            var lines = DraftLines
                .Select(l => new PurchaseRepository.PurchaseLine(l.ProductId, l.Quantity, l.UnitCost))
                .ToList();

            var purchaseId = _repo.RegisterPurchase(SelectedSupplier?.Id, _userId, lines);
            DraftLines.Clear();
            UpdateDraftTotal();
            LoadData();
            SelectedPurchase = Purchases.FirstOrDefault(p => p.Id == purchaseId);
            SetStatus($"Compra #{purchaseId} registrada. Stock y costo promedio actualizados.", "#16A34A");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    public void ConfirmAnnul(Purchase purchase)
    {
        try
        {
            _repo.Annul(purchase.Id, _userId);
            LoadData();
            SelectedPurchase = Purchases.FirstOrDefault(p => p.Id == purchase.Id);
            SetStatus($"Compra #{purchase.Id} anulada.", "#16A34A");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void SetStatus(string message, string color)
    {
        StatusMessage = message;
        StatusColor = color;
    }
}
