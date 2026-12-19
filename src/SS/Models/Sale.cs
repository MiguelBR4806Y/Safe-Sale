using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class Sale : ObservableObject
{
    private int _id;
    private int _userId;
    private string _userName = "";
    private decimal _subtotal;
    private decimal _ivaRate;
    private decimal _ivaAmount;
    private decimal _total;
    private decimal _discount;
    private decimal _totalCost;
    private string _paymentMethod = "";
    private string _estado = "completada";
    private int? _clientId;
    private string _clientName = "";
    private decimal? _cashReceived;
    private decimal? _changeAmount;
    private DateTime? _anuladaEn;
    private string _motivoAnulacion = "";
    private DateTime _createdAt = DateTime.Now;
    private int _lineCount;
    private int _unitsCount;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public int UserId { get => _userId; set => SetProperty(ref _userId, value); }
    public string UserName { get => _userName; set => SetProperty(ref _userName, value); }
    public decimal Subtotal { get => _subtotal; set => SetProperty(ref _subtotal, value); }
    public decimal IvaRate { get => _ivaRate; set => SetProperty(ref _ivaRate, value); }
    public decimal IvaAmount { get => _ivaAmount; set => SetProperty(ref _ivaAmount, value); }
    public decimal Total { get => _total; set => SetProperty(ref _total, value); }
    public decimal Discount { get => _discount; set => SetProperty(ref _discount, value); }
    public decimal TotalCost { get => _totalCost; set => SetProperty(ref _totalCost, value); }
    public string PaymentMethod { get => _paymentMethod; set => SetProperty(ref _paymentMethod, value); }
    public string Estado { get => _estado; set { SetProperty(ref _estado, value); OnPropertyChanged(nameof(IsAnulada)); OnPropertyChanged(nameof(EstadoLabel)); OnPropertyChanged(nameof(EstadoColor)); } }
    public int? ClientId { get => _clientId; set => SetProperty(ref _clientId, value); }
    public string ClientName { get => _clientName; set => SetProperty(ref _clientName, value); }
    public decimal? CashReceived { get => _cashReceived; set => SetProperty(ref _cashReceived, value); }
    public decimal? ChangeAmount { get => _changeAmount; set => SetProperty(ref _changeAmount, value); }
    public DateTime? AnuladaEn { get => _anuladaEn; set => SetProperty(ref _anuladaEn, value); }
    public string MotivoAnulacion { get => _motivoAnulacion; set => SetProperty(ref _motivoAnulacion, value); }
    public DateTime CreatedAt { get => _createdAt; set => SetProperty(ref _createdAt, value); }
    public int LineCount { get => _lineCount; set => SetProperty(ref _lineCount, value); }
    public int UnitsCount { get => _unitsCount; set => SetProperty(ref _unitsCount, value); }

    public bool HasIva => IvaAmount > 0;
    public bool HasDiscount => Discount > 0;
    public bool IsAnulada => string.Equals(Estado, "anulada", StringComparison.OrdinalIgnoreCase);
    public string EstadoLabel => IsAnulada ? "ANULADA" : "COMPLETADA";
    public string EstadoColor => IsAnulada ? "#DC2626" : "#16A34A";
    public string TotalLabel => $"${Total:F2}";
    public string DiscountLabel => Discount > 0 ? $"-${Discount:F2}" : "$0.00";
    public string ProfitLabel => $"${(Total - IvaAmount - TotalCost - Discount):F2}";
    public string SummaryLabel => LineCount == 1
        ? $"1 producto · {UnitsCount} unidades"
        : $"{LineCount} productos · {UnitsCount} unidades";
}
