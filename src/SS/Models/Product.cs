using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class Product : ObservableObject
{
    private int _id;
    private string _name = string.Empty;
    private string _description = string.Empty;
    private string _barcode = string.Empty;
    private decimal _price;
    private decimal _cost;
    private int _stock;
    private int _minStock = 5;
    private int _categoryId;
    private int? _supplierId;
    private string _supplierName = string.Empty;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Description { get => _description; set => SetProperty(ref _description, value); }
    public string Barcode { get => _barcode; set => SetProperty(ref _barcode, value); }
    public decimal Price { get => _price; set { SetProperty(ref _price, value); OnPropertyChanged(nameof(MarginLabel)); OnPropertyChanged(nameof(MarginPercent)); } }
    public decimal Cost { get => _cost; set { SetProperty(ref _cost, value); OnPropertyChanged(nameof(MarginLabel)); OnPropertyChanged(nameof(MarginPercent)); } }
    public int Stock { get => _stock; set { SetProperty(ref _stock, value); OnPropertyChanged(nameof(IsLowStock)); } }
    public int MinStock { get => _minStock; set { SetProperty(ref _minStock, value); OnPropertyChanged(nameof(IsLowStock)); } }
    public int CategoryId { get => _categoryId; set => SetProperty(ref _categoryId, value); }
    public int? SupplierId { get => _supplierId; set => SetProperty(ref _supplierId, value); }
    public string SupplierName { get => _supplierName; set => SetProperty(ref _supplierName, value); }

    public bool IsLowStock => Stock <= MinStock;
    public decimal Margin => Price - Cost;
    public string MarginLabel => $"${Margin:F2}";
    public decimal MarginPercent => Price > 0 ? (Price - Cost) / Price * 100m : 0m;
    public string PriceLabel => $"${Price:F2}";
    public string CostLabel => $"${Cost:F2}";
}
