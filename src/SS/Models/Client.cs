using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class Client : ObservableObject
{
    private int _id;
    private string _name = string.Empty;
    private string _code = string.Empty;
    private string _phone = string.Empty;
    private string _email = string.Empty;
    private decimal _creditLimit;
    private decimal _creditUsed;
    private DateTime _createdAt = DateTime.Now;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Code { get => _code; set => SetProperty(ref _code, value); }
    public string Phone { get => _phone; set => SetProperty(ref _phone, value); }
    public string Email { get => _email; set => SetProperty(ref _email, value); }
    public decimal CreditLimit { get => _creditLimit; set { SetProperty(ref _creditLimit, value); OnPropertyChanged(nameof(CreditAvailable)); OnPropertyChanged(nameof(CreditAvailableLabel)); } }
    public decimal CreditUsed { get => _creditUsed; set { SetProperty(ref _creditUsed, value); OnPropertyChanged(nameof(CreditAvailable)); OnPropertyChanged(nameof(CreditAvailableLabel)); OnPropertyChanged(nameof(CreditUsedLabel)); } }
    public DateTime CreatedAt { get => _createdAt; set => SetProperty(ref _createdAt, value); }

    public decimal CreditAvailable => CreditLimit - CreditUsed;
    public string CreditAvailableLabel => $"${CreditAvailable:F2}";
    public string CreditUsedLabel => $"${CreditUsed:F2}";
    public string CreditLimitLabel => $"${CreditLimit:F2}";
    public string DisplayLabel => $"{Name} ({Code})";
}
