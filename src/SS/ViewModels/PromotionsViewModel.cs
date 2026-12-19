using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SS.Data;
using SS.Models;

namespace SS.ViewModels;

public partial class PromotionsViewModel : ViewModelBase
{
    private readonly PromotionRepository _repo;
    private readonly ProductRepository _productRepo;
    private readonly CategoryRepository _categoryRepo;

    [ObservableProperty]
    private ObservableCollection<Promotion> _promotions = new();

    [ObservableProperty]
    private Promotion? _selectedPromotion;

    [ObservableProperty]
    private string _nameInput = "";

    [ObservableProperty]
    private string _selectedKind = "porcentaje";

    [ObservableProperty]
    private string _valueInput = "0";

    [ObservableProperty]
    private string _selectedTargetType = "Todo el inventario";

    [ObservableProperty]
    private Product? _selectedProduct;

    [ObservableProperty]
    private Category? _selectedCategory;

    [ObservableProperty]
    private bool _active = true;

    [ObservableProperty]
    private DateTimeOffset? _startDate;

    [ObservableProperty]
    private DateTimeOffset? _endDate;

    [ObservableProperty]
    private ObservableCollection<Product> _products = new();

    [ObservableProperty]
    private ObservableCollection<Category> _categories = new();

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public string[] Kinds { get; } = { "porcentaje", "monto", "2x1" };
    public string[] TargetTypes { get; } = { "Todo el inventario", "Producto", "Categoría" };

    public bool IsEditing => SelectedPromotion != null;
    public string FormTitle => IsEditing ? $"Editar promoción #{SelectedPromotion!.Id}" : "Nueva promoción";
    public bool ShowValue => SelectedKind != "2x1";
    public bool ShowProductTarget => SelectedTargetType == "Producto";
    public bool ShowCategoryTarget => SelectedTargetType == "Categoría";
    public string ValueHint => SelectedKind switch
    {
        "porcentaje" => "Porcentaje de descuento (0 a 100)",
        "monto" => "Monto fijo a descontar",
        _ => "En 2x1 el valor no es necesario"
    };

    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand NewCommand { get; }
    public ICommand RefreshCommand { get; }

    public PromotionsViewModel(string connectionString)
    {
        _repo = new PromotionRepository(connectionString);
        _productRepo = new ProductRepository(connectionString);
        _categoryRepo = new CategoryRepository(connectionString);

        SaveCommand = new RelayCommand(OnSave);
        DeleteCommand = new RelayCommand(OnDelete);
        NewCommand = new RelayCommand(OnNew);
        RefreshCommand = new RelayCommand(LoadData);

        LoadData();
    }

    public void LoadData()
    {
        var selectedId = SelectedPromotion?.Id;
        Products = _productRepo.GetAll();
        Categories = _categoryRepo.GetAll();
        Promotions = _repo.GetAll();
        if (selectedId.HasValue)
            SelectedPromotion = Promotions.FirstOrDefault(p => p.Id == selectedId.Value);
    }

    partial void OnSelectedPromotionChanged(Promotion? value)
    {
        if (value != null)
        {
            NameInput = value.Name;
            SelectedKind = value.Kind;
            ValueInput = value.Value.ToString("0.##", CultureInfo.InvariantCulture);
            Active = value.Active;
            StartDate = value.StartDate.HasValue ? new DateTimeOffset(value.StartDate.Value) : null;
            EndDate = value.EndDate.HasValue ? new DateTimeOffset(value.EndDate.Value) : null;
            SelectedProduct = value.ProductId.HasValue ? Products.FirstOrDefault(p => p.Id == value.ProductId.Value) : null;
            SelectedCategory = value.CategoryId.HasValue ? Categories.FirstOrDefault(c => c.Id == value.CategoryId.Value) : null;
            SelectedTargetType = value.ProductId.HasValue ? "Producto"
                : value.CategoryId.HasValue ? "Categoría"
                : "Todo el inventario";
        }
        else
        {
            SelectedTargetType = "Todo el inventario";
            SelectedProduct = null;
            SelectedCategory = null;
        }
        NotifyForm();
    }

    partial void OnSelectedKindChanged(string value) => NotifyForm();
    partial void OnSelectedTargetTypeChanged(string value) => NotifyForm();

    private void NotifyForm()
    {
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(ShowValue));
        OnPropertyChanged(nameof(ShowProductTarget));
        OnPropertyChanged(nameof(ShowCategoryTarget));
        OnPropertyChanged(nameof(ValueHint));
    }

    private void OnNew()
    {
        SelectedPromotion = null;
        NameInput = "";
        SelectedKind = "porcentaje";
        ValueInput = "0";
        Active = true;
        StartDate = null;
        EndDate = null;
        SelectedProduct = null;
        SelectedCategory = null;
        SelectedTargetType = "Todo el inventario";
        StatusMessage = "";
        NotifyForm();
    }

    private void OnSave()
    {
        var name = (NameInput ?? "").Trim();
        if (name.Length < 2)
        {
            SetStatus("El nombre de la promoción es obligatorio.", "#DC2626");
            return;
        }

        decimal value = 0m;
        if (SelectedKind != "2x1")
        {
            var raw = (ValueInput ?? "").Trim().Replace(',', '.');
            if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) || value <= 0)
            {
                SetStatus("El valor debe ser un número mayor a 0.", "#DC2626");
                return;
            }
            if (SelectedKind == "porcentaje" && value > 100)
            {
                SetStatus("El porcentaje no puede superar 100.", "#DC2626");
                return;
            }
        }

        int? productId = null;
        int? categoryId = null;
        if (SelectedTargetType == "Producto")
        {
            if (SelectedProduct == null)
            {
                SetStatus("Seleccione el producto de la promoción.", "#D97706");
                return;
            }
            productId = SelectedProduct.Id;
        }
        else if (SelectedTargetType == "Categoría")
        {
            if (SelectedCategory == null)
            {
                SetStatus("Seleccione la categoría de la promoción.", "#D97706");
                return;
            }
            categoryId = SelectedCategory.Id;
        }

        if (StartDate.HasValue && EndDate.HasValue && EndDate.Value.Date < StartDate.Value.Date)
        {
            SetStatus("La fecha final no puede ser anterior a la inicial.", "#DC2626");
            return;
        }

        try
        {
            var promotion = SelectedPromotion ?? new Promotion();
            promotion.Name = name;
            promotion.Kind = SelectedKind;
            promotion.Value = value;
            promotion.ProductId = productId;
            promotion.CategoryId = categoryId;
            promotion.Active = Active;
            promotion.StartDate = StartDate?.DateTime.Date;
            promotion.EndDate = EndDate?.DateTime.Date;

            if (SelectedPromotion == null)
            {
                _repo.Add(promotion);
                LoadData();
                SetStatus("Promoción creada.", "#16A34A");
            }
            else
            {
                var id = promotion.Id;
                _repo.Update(promotion);
                LoadData();
                SelectedPromotion = Promotions.FirstOrDefault(p => p.Id == id);
                SetStatus("Promoción actualizada.", "#16A34A");
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnDelete()
    {
        if (SelectedPromotion == null) return;
        try
        {
            _repo.Delete(SelectedPromotion.Id);
            SelectedPromotion = null;
            LoadData();
            SetStatus("Promoción eliminada.", "#16A34A");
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
