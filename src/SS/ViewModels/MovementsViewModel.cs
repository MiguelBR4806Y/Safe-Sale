using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SS.Data;
using SS.Models;

namespace SS.ViewModels;

public partial class MovementsViewModel : ViewModelBase
{
    private readonly ProductRepository _repo;

    [ObservableProperty]
    private ObservableCollection<Product> _products = new();

    [ObservableProperty]
    private Product? _selectedProduct;

    [ObservableProperty]
    private ObservableCollection<StockMovement> _movements = new();

    public ICommand RefreshCommand { get; }

    public MovementsViewModel(string connectionString)
    {
        _repo = new ProductRepository(connectionString);
        RefreshCommand = new RelayCommand(LoadData);
        LoadData();
    }

    public void LoadData()
    {
        var selectedId = SelectedProduct?.Id;
        var products = _repo.GetAll();
        var list = new ObservableCollection<Product>
        {
            new Product { Id = 0, Name = "Todos los productos" }
        };
        foreach (var product in products)
            list.Add(product);
        Products = list;
        SelectedProduct = selectedId.HasValue
            ? Products.FirstOrDefault(p => p.Id == selectedId.Value)
            : Products.FirstOrDefault();

        ReloadMovements();
    }

    partial void OnSelectedProductChanged(Product? value)
    {
        ReloadMovements();
    }

    private void ReloadMovements()
    {
        var productId = SelectedProduct is { Id: > 0 } ? SelectedProduct.Id : (int?)null;
        Movements = _repo.GetMovements(productId, 300);
    }
}
