using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class Purchase : ObservableObject
{
    private int _id;
    private int? _supplierId;
    private string _supplierName = "";
    private string _userName = "";
    private decimal _total;
    private string _status = "completada";
    private DateTime _createdAt = DateTime.Now;
    private DateTime? _annulledAt;
    private int _itemCount;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public int? SupplierId { get => _supplierId; set => SetProperty(ref _supplierId, value); }
    public string SupplierName { get => _supplierName; set => SetProperty(ref _supplierName, value); }
    public string UserName { get => _userName; set => SetProperty(ref _userName, value); }
    public decimal Total { get => _total; set => SetProperty(ref _total, value); }
    public string Status { get => _status; set { SetProperty(ref _status, value); OnPropertyChanged(nameof(IsAnulada)); OnPropertyChanged(nameof(StatusLabel)); } }
    public DateTime CreatedAt { get => _createdAt; set => SetProperty(ref _createdAt, value); }
    public DateTime? AnnulledAt { get => _annulledAt; set => SetProperty(ref _annulledAt, value); }
    public int ItemCount { get => _itemCount; set => SetProperty(ref _itemCount, value); }

    public bool IsAnulada => string.Equals(Status, "anulada", StringComparison.OrdinalIgnoreCase);
    public string StatusLabel => IsAnulada ? "ANULADA" : "COMPLETADA";
    public string TotalLabel => $"${Total:F2}";
    public string SupplierLabel => string.IsNullOrWhiteSpace(SupplierName) ? "Sin proveedor" : SupplierName;
}

public partial class PurchaseItem : ObservableObject
{
    private int _id;
    private int _purchaseId;
    private int _productId;
    private string _productName = "";
    private int _quantity;
    private decimal _unitCost;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public int PurchaseId { get => _purchaseId; set => SetProperty(ref _purchaseId, value); }
    public int ProductId { get => _productId; set => SetProperty(ref _productId, value); }
    public string ProductName { get => _productName; set => SetProperty(ref _productName, value); }
    public int Quantity { get => _quantity; set { SetProperty(ref _quantity, value); OnPropertyChanged(nameof(Subtotal)); } }
    public decimal UnitCost { get => _unitCost; set { SetProperty(ref _unitCost, value); OnPropertyChanged(nameof(Subtotal)); } }
    public decimal Subtotal => Quantity * UnitCost;
    public string UnitCostLabel => $"${UnitCost:F2}";
    public string SubtotalLabel => $"${Subtotal:F2}";
}
