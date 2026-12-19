using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class Expense : ObservableObject
{
    private int _id;
    private string _category = string.Empty;
    private string _description = string.Empty;
    private decimal _amount;
    private DateTime _expenseDate = DateTime.Now;
    private int? _purchaseId;
    private DateTime _createdAt = DateTime.Now;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public string Category { get => _category; set => SetProperty(ref _category, value); }
    public string Description { get => _description; set => SetProperty(ref _description, value); }
    public decimal Amount { get => _amount; set => SetProperty(ref _amount, value); }
    public DateTime ExpenseDate { get => _expenseDate; set => SetProperty(ref _expenseDate, value); }
    public int? PurchaseId { get => _purchaseId; set { SetProperty(ref _purchaseId, value); OnPropertyChanged(nameof(IsFromPurchase)); OnPropertyChanged(nameof(SourceLabel)); } }
    public DateTime CreatedAt { get => _createdAt; set => SetProperty(ref _createdAt, value); }

    public bool IsFromPurchase => PurchaseId.HasValue;
    public string SourceLabel => IsFromPurchase ? "Compra" : "Manual";
    public string AmountLabel => $"${Amount:F2}";
    public string DateLabel => ExpenseDate.ToString("dd/MM/yyyy");
}
