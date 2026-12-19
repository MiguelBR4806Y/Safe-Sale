using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SS.Data;
using SS.Models;
using SS.Services;

namespace SS.ViewModels;

public partial class ExpensesViewModel : ViewModelBase
{
    private readonly ExpenseRepository _repo;
    private readonly int _userId;

    [ObservableProperty]
    private ObservableCollection<Expense> _expenses = new();

    [ObservableProperty]
    private ObservableCollection<string> _categories = new();

    [ObservableProperty]
    private Expense? _selectedExpense;

    [ObservableProperty]
    private string _categoryInput = "general";

    [ObservableProperty]
    private string _descriptionInput = "";

    [ObservableProperty]
    private string _amountInput = "";

    [ObservableProperty]
    private DateTimeOffset? _expenseDate = DateTimeOffset.Now;

    [ObservableProperty]
    private DateTimeOffset? _filterFrom = new DateTimeOffset(new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1));

    [ObservableProperty]
    private DateTimeOffset? _filterTo = DateTimeOffset.Now;

    [ObservableProperty]
    private decimal _totalAmount;

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public bool IsEditing => SelectedExpense != null;
    public string FormTitle => IsEditing ? $"Editar gasto #{SelectedExpense!.Id}" : "Nuevo gasto";
    public bool IsFromPurchase => SelectedExpense?.IsFromPurchase ?? false;
    public string TotalLabel => $"${TotalAmount:F2}";

    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand NewCommand { get; }
    public ICommand RefreshCommand { get; }

    public ExpensesViewModel(string connectionString, User user)
    {
        _repo = new ExpenseRepository(connectionString);
        _userId = user.Id;
        SaveCommand = new RelayCommand(OnSave);
        DeleteCommand = new RelayCommand(OnDelete);
        NewCommand = new RelayCommand(OnNew);
        RefreshCommand = new RelayCommand(LoadData);
        LoadData();
    }

    public void LoadData()
    {
        var from = (FilterFrom?.DateTime ?? DateTime.Today.AddDays(-30)).Date;
        var to = (FilterTo?.DateTime ?? DateTime.Today).Date.AddDays(1).AddSeconds(-1);
        var selectedId = SelectedExpense?.Id;
        Expenses = _repo.GetAll(from, to);
        Categories = _repo.GetCategories();
        TotalAmount = Expenses.Sum(e => e.Amount);
        OnPropertyChanged(nameof(TotalLabel));
        if (selectedId.HasValue)
            SelectedExpense = Expenses.FirstOrDefault(e => e.Id == selectedId.Value);
    }

    partial void OnSelectedExpenseChanged(Expense? value)
    {
        if (value != null)
        {
            CategoryInput = value.Category;
            DescriptionInput = value.Description;
            AmountInput = value.Amount.ToString("0.##", CultureInfo.InvariantCulture);
            ExpenseDate = new DateTimeOffset(value.ExpenseDate);
        }
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(IsFromPurchase));
    }

    private void OnNew()
    {
        SelectedExpense = null;
        CategoryInput = "general";
        DescriptionInput = "";
        AmountInput = "";
        ExpenseDate = DateTimeOffset.Now;
        StatusMessage = "";
    }

    private void OnSave()
    {
        var category = (CategoryInput ?? "").Trim();
        if (category.Length == 0)
        {
            SetStatus("La categoría es obligatoria.", "#DC2626");
            return;
        }

        if (!InputValidator.TryParseMoney(AmountInput, out var amount, out var amountError) || amount <= 0)
        {
            SetStatus(amountError == "" ? "El monto debe ser mayor a 0." : amountError, "#DC2626");
            return;
        }

        try
        {
            var expense = SelectedExpense ?? new Expense();
            expense.Category = category;
            expense.Description = DescriptionInput?.Trim() ?? "";
            expense.Amount = amount;
            expense.ExpenseDate = (ExpenseDate?.DateTime ?? DateTime.Now);

            if (SelectedExpense == null)
            {
                _repo.Add(expense, _userId);
                LoadData();
                SetStatus("Gasto registrado.", "#16A34A");
            }
            else
            {
                var id = expense.Id;
                _repo.Update(expense);
                LoadData();
                SelectedExpense = Expenses.FirstOrDefault(e => e.Id == id);
                SetStatus("Gasto actualizado.", "#16A34A");
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnDelete()
    {
        if (SelectedExpense == null) return;
        try
        {
            _repo.Delete(SelectedExpense.Id);
            SelectedExpense = null;
            LoadData();
            SetStatus("Gasto eliminado.", "#16A34A");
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
