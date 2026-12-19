using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class Employee : ObservableObject
{
    private int _id;
    private string _name = string.Empty;
    private string _position = string.Empty;
    private decimal _salary;
    private bool _active = true;
    private DateTime? _hireDate;
    private int? _userId;
    private decimal _commissionPct;
    private DateTime _createdAt = DateTime.Now;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Position { get => _position; set => SetProperty(ref _position, value); }
    public decimal Salary { get => _salary; set => SetProperty(ref _salary, value); }
    public bool Active { get => _active; set { SetProperty(ref _active, value); OnPropertyChanged(nameof(ActiveLabel)); } }
    public DateTime? HireDate { get => _hireDate; set => SetProperty(ref _hireDate, value); }
    public int? UserId { get => _userId; set => SetProperty(ref _userId, value); }
    public decimal CommissionPct { get => _commissionPct; set => SetProperty(ref _commissionPct, value); }
    public DateTime CreatedAt { get => _createdAt; set => SetProperty(ref _createdAt, value); }

    public string ActiveLabel => Active ? "Activo" : "Inactivo";
    public string SalaryLabel => $"${Salary:F2}";
    public string HireDateLabel => HireDate?.ToString("dd/MM/yyyy") ?? "—";
}

public partial class Bonus : ObservableObject
{
    private int _id;
    private int _employeeId;
    private string _employeeName = string.Empty;
    private string _concept = string.Empty;
    private decimal _amount;
    private DateTime _date = DateTime.Today;
    private bool _recurring;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public int EmployeeId { get => _employeeId; set => SetProperty(ref _employeeId, value); }
    public string EmployeeName { get => _employeeName; set => SetProperty(ref _employeeName, value); }
    public string Concept { get => _concept; set => SetProperty(ref _concept, value); }
    public decimal Amount { get => _amount; set => SetProperty(ref _amount, value); }
    public DateTime Date { get => _date; set => SetProperty(ref _date, value); }
    public bool Recurring { get => _recurring; set { SetProperty(ref _recurring, value); OnPropertyChanged(nameof(RecurringLabel)); } }

    public string AmountLabel => $"${Amount:F2}";
    public string DateLabel => Date.ToString("dd/MM/yyyy");
    public string RecurringLabel => Recurring ? "Recurrente" : "Puntual";
}

public partial class Vacation : ObservableObject
{
    private int _id;
    private int _employeeId;
    private decimal _days;
    private DateTime _takenDate = DateTime.Today;
    private string _note = string.Empty;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public int EmployeeId { get => _employeeId; set => SetProperty(ref _employeeId, value); }
    public decimal Days { get => _days; set => SetProperty(ref _days, value); }
    public DateTime TakenDate { get => _takenDate; set => SetProperty(ref _takenDate, value); }
    public string Note { get => _note; set => SetProperty(ref _note, value); }

    public string DaysLabel => $"{Days:0.##} días";
    public string DateLabel => TakenDate.ToString("dd/MM/yyyy");
}

public partial class StockMovement : ObservableObject
{
    private int _id;
    private int _productId;
    private string _productName = string.Empty;
    private string _kind = string.Empty;
    private int _quantity;
    private string _reference = string.Empty;
    private DateTime _createdAt = DateTime.Now;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public int ProductId { get => _productId; set => SetProperty(ref _productId, value); }
    public string ProductName { get => _productName; set => SetProperty(ref _productName, value); }
    public string Kind { get => _kind; set => SetProperty(ref _kind, value); }
    public int Quantity { get => _quantity; set => SetProperty(ref _quantity, value); }
    public string Reference { get => _reference; set => SetProperty(ref _reference, value); }
    public DateTime CreatedAt { get => _createdAt; set => SetProperty(ref _createdAt, value); }

    public string DateLabel => CreatedAt.ToString("dd/MM/yyyy HH:mm");
}

public partial class AuditEvent : ObservableObject
{
    private int _id;
    private int? _userId;
    private string _userName = string.Empty;
    private string _kind = string.Empty;
    private string _entity = string.Empty;
    private int? _entityId;
    private string _detail = string.Empty;
    private DateTime _createdAt = DateTime.Now;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public int? UserId { get => _userId; set => SetProperty(ref _userId, value); }
    public string UserName { get => _userName; set => SetProperty(ref _userName, value); }
    public string Kind { get => _kind; set => SetProperty(ref _kind, value); }
    public string Entity { get => _entity; set => SetProperty(ref _entity, value); }
    public int? EntityId { get => _entityId; set => SetProperty(ref _entityId, value); }
    public string Detail { get => _detail; set => SetProperty(ref _detail, value); }
    public DateTime CreatedAt { get => _createdAt; set => SetProperty(ref _createdAt, value); }

    public string DateLabel => CreatedAt.ToString("dd/MM/yyyy HH:mm");
    public string KindLabel => Kind.Replace("_", " ");
}
