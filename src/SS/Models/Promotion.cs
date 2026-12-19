using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class Promotion : ObservableObject
{
    private int _id;
    private string _name = string.Empty;
    private string _kind = "porcentaje";
    private decimal _value;
    private int? _productId;
    private int? _categoryId;
    private bool _active = true;
    private DateTime? _startDate;
    private DateTime? _endDate;
    private string _targetName = "Todo el inventario";

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Kind { get => _kind; set { SetProperty(ref _kind, value); OnPropertyChanged(nameof(KindLabel)); OnPropertyChanged(nameof(ValueLabel)); } }
    public decimal Value { get => _value; set { SetProperty(ref _value, value); OnPropertyChanged(nameof(ValueLabel)); } }
    public int? ProductId { get => _productId; set => SetProperty(ref _productId, value); }
    public int? CategoryId { get => _categoryId; set => SetProperty(ref _categoryId, value); }
    public bool Active { get => _active; set { SetProperty(ref _active, value); OnPropertyChanged(nameof(ActiveLabel)); } }
    public DateTime? StartDate { get => _startDate; set => SetProperty(ref _startDate, value); }
    public DateTime? EndDate { get => _endDate; set => SetProperty(ref _endDate, value); }
    public string TargetName { get => _targetName; set => SetProperty(ref _targetName, value); }

    public string KindLabel => Kind switch
    {
        "porcentaje" => "Porcentaje",
        "monto" => "Monto fijo",
        "2x1" => "2x1",
        _ => Kind
    };

    public string ValueLabel => Kind switch
    {
        "porcentaje" => $"{Value:0.##}%",
        "2x1" => "Paga 1, lleva 2",
        _ => $"${Value:F2}"
    };

    public string ActiveLabel => Active ? "Activa" : "Inactiva";
    public string DateRangeLabel => StartDate.HasValue || EndDate.HasValue
        ? $"{(StartDate?.ToString("dd/MM/yyyy") ?? "—")} a {(EndDate?.ToString("dd/MM/yyyy") ?? "—")}"
        : "Sin límite";
}
