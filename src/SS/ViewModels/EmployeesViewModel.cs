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

public partial class PayrollRow : ObservableObject
{
    public string EmployeeName { get; set; } = "";
    public string Position { get; set; } = "";
    public decimal Salary { get; set; }
    public decimal Bonuses { get; set; }
    public decimal Commission { get; set; }
    public decimal Gross { get; set; }
    public decimal InssEmployee { get; set; }
    public decimal Ir { get; set; }
    public decimal Net { get; set; }
    public decimal EmployerCost { get; set; }
    public decimal VacationBalanceDays { get; set; }
    public decimal VacationValue { get; set; }

    public string SalaryLabel => $"${Salary:F2}";
    public string BonusesLabel => $"${Bonuses:F2}";
    public string CommissionLabel => $"${Commission:F2}";
    public string GrossLabel => $"${Gross:F2}";
    public string InssLabel => $"${InssEmployee:F2}";
    public string IrLabel => $"${Ir:F2}";
    public string NetLabel => $"${Net:F2}";
    public string EmployerCostLabel => $"${EmployerCost:F2}";
    public string VacationLabel => $"{VacationBalanceDays:0.##} días (${VacationValue:F2})";
}

public partial class EmployeesViewModel : ViewModelBase
{
    private readonly EmployeeRepository _repo;
    private readonly UserRepository _userRepo;
    private readonly int _userId;

    [ObservableProperty]
    private ObservableCollection<Employee> _employees = new();

    [ObservableProperty]
    private Employee? _selectedEmployee;

    [ObservableProperty]
    private ObservableCollection<User> _users = new();

    [ObservableProperty]
    private User? _selectedUser;

    [ObservableProperty]
    private string _nameInput = "";

    [ObservableProperty]
    private string _positionInput = "";

    [ObservableProperty]
    private string _salaryInput = "0";

    [ObservableProperty]
    private string _commissionPctInput = "0";

    [ObservableProperty]
    private bool _active = true;

    [ObservableProperty]
    private DateTimeOffset? _hireDateInput;

    [ObservableProperty]
    private ObservableCollection<Bonus> _bonuses = new();

    [ObservableProperty]
    private ObservableCollection<Vacation> _vacations = new();

    [ObservableProperty]
    private ObservableCollection<PayrollRow> _payrollRows = new();

    [ObservableProperty]
    private DateTimeOffset? _payrollMonth = DateTimeOffset.Now;

    [ObservableProperty]
    private string _bonusConceptInput = "";

    [ObservableProperty]
    private string _bonusAmountInput = "";

    [ObservableProperty]
    private DateTimeOffset? _bonusDateInput = DateTimeOffset.Now;

    [ObservableProperty]
    private bool _bonusRecurring;

    [ObservableProperty]
    private string _vacationDaysInput = "1";

    [ObservableProperty]
    private DateTimeOffset? _vacationDateInput = DateTimeOffset.Now;

    [ObservableProperty]
    private string _vacationNoteInput = "";

    [ObservableProperty]
    private string _balanceLabel = "0 días";

    [ObservableProperty]
    private string _vacationValueLabel = "$0.00";

    [ObservableProperty]
    private string _payrollGrossLabel = "$0.00";

    [ObservableProperty]
    private string _payrollInssLabel = "$0.00";

    [ObservableProperty]
    private string _payrollIrLabel = "$0.00";

    [ObservableProperty]
    private string _payrollNetLabel = "$0.00";

    [ObservableProperty]
    private string _payrollEmployerCostLabel = "$0.00";

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public bool IsEditing => SelectedEmployee != null;
    public string FormTitle => IsEditing ? $"Editar empleado #{SelectedEmployee!.Id}" : "Nuevo empleado";
    public bool HasSelectedEmployee => SelectedEmployee != null;

    public ICommand SaveEmployeeCommand { get; }
    public ICommand DeleteEmployeeCommand { get; }
    public ICommand NewEmployeeCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand AddBonusCommand { get; }
    public ICommand DeleteBonusCommand { get; }
    public ICommand AddVacationCommand { get; }
    public ICommand DeleteVacationCommand { get; }

    public EmployeesViewModel(string connectionString, User currentUser)
    {
        _repo = new EmployeeRepository(connectionString);
        _userRepo = new UserRepository(connectionString);
        _userId = currentUser.Id;

        SaveEmployeeCommand = new RelayCommand(OnSaveEmployee);
        DeleteEmployeeCommand = new RelayCommand(OnDeleteEmployee);
        NewEmployeeCommand = new RelayCommand(OnNewEmployee);
        RefreshCommand = new RelayCommand(LoadData);
        AddBonusCommand = new RelayCommand(OnAddBonus);
        DeleteBonusCommand = new RelayCommand<Bonus>(OnDeleteBonus);
        AddVacationCommand = new RelayCommand(OnAddVacation);
        DeleteVacationCommand = new RelayCommand<Vacation>(OnDeleteVacation);

        LoadData();
    }

    public void LoadData()
    {
        var selectedId = SelectedEmployee?.Id;
        Employees = _repo.GetAll();
        Users = _userRepo.GetAll();
        if (selectedId.HasValue)
            SelectedEmployee = Employees.FirstOrDefault(e => e.Id == selectedId.Value);
        BuildPayroll();
    }

    partial void OnSelectedEmployeeChanged(Employee? value)
    {
        if (value != null)
        {
            NameInput = value.Name;
            PositionInput = value.Position;
            SalaryInput = value.Salary.ToString("0.##", CultureInfo.InvariantCulture);
            CommissionPctInput = value.CommissionPct.ToString("0.##", CultureInfo.InvariantCulture);
            Active = value.Active;
            HireDateInput = value.HireDate.HasValue ? new DateTimeOffset(value.HireDate.Value) : null;
            SelectedUser = Users.FirstOrDefault(u => u.Id == value.UserId);
            LoadEmployeeDetails(value.Id);
        }
        else
        {
            Bonuses = new ObservableCollection<Bonus>();
            Vacations = new ObservableCollection<Vacation>();
            BalanceLabel = "0 días";
            VacationValueLabel = "$0.00";
            SelectedUser = null;
        }
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(HasSelectedEmployee));
    }

    private void LoadEmployeeDetails(int employeeId)
    {
        var employee = SelectedEmployee;
        Bonuses = _repo.GetBonuses(employeeId);
        Vacations = _repo.GetVacations(employeeId);

        if (employee != null)
        {
            var taken = Vacations.Sum(v => v.Days);
            var balance = PayrollCalculator.VacationBalance(employee.HireDate ?? employee.CreatedAt, taken, DateTime.Today);
            BalanceLabel = $"{balance:0.##} días";
            VacationValueLabel = $"${(employee.Salary / 30m * balance):F2}";
        }
    }

    partial void OnPayrollMonthChanged(DateTimeOffset? value)
    {
        BuildPayroll();
    }

    private void BuildPayroll()
    {
        var monthStart = new DateTime((PayrollMonth?.Year ?? DateTime.Now.Year), (PayrollMonth?.Month ?? DateTime.Now.Month), 1);
        var monthEnd = monthStart.AddMonths(1).AddSeconds(-1);

        var rows = new ObservableCollection<PayrollRow>();
        decimal grossTotal = 0, inssTotal = 0, irTotal = 0, netTotal = 0, employerTotal = 0;

        foreach (var employee in Employees.Where(e => e.Active))
        {
            var bonuses = _repo.GetBonusTotalForPeriod(employee.Id, monthStart, monthEnd);
            var pct = employee.CommissionPct > 0
                ? employee.CommissionPct
                : Users.FirstOrDefault(u => u.Id == employee.UserId)?.CommissionPct ?? 0m;
            var commission = _repo.GetCommissionForUser(employee.UserId, pct, monthStart, monthEnd);
            var gross = employee.Salary + bonuses + commission;
            var calc = PayrollCalculator.Calculate(gross);

            var taken = _repo.GetVacations(employee.Id).Sum(v => v.Days);
            var balance = PayrollCalculator.VacationBalance(employee.HireDate ?? employee.CreatedAt, taken, DateTime.Today);
            var vacationValue = employee.Salary / 30m * balance;

            rows.Add(new PayrollRow
            {
                EmployeeName = employee.Name,
                Position = employee.Position,
                Salary = employee.Salary,
                Bonuses = bonuses,
                Commission = commission,
                Gross = calc.Gross,
                InssEmployee = calc.InssEmployee,
                Ir = calc.Ir,
                Net = calc.Net,
                EmployerCost = calc.EmployerCost,
                VacationBalanceDays = balance,
                VacationValue = vacationValue
            });

            grossTotal += calc.Gross;
            inssTotal += calc.InssEmployee;
            irTotal += calc.Ir;
            netTotal += calc.Net;
            employerTotal += calc.EmployerCost;
        }

        PayrollRows = rows;
        PayrollGrossLabel = $"${grossTotal:F2}";
        PayrollInssLabel = $"${inssTotal:F2}";
        PayrollIrLabel = $"${irTotal:F2}";
        PayrollNetLabel = $"${netTotal:F2}";
        PayrollEmployerCostLabel = $"${employerTotal:F2}";
    }

    private void OnNewEmployee()
    {
        SelectedEmployee = null;
        NameInput = "";
        PositionInput = "";
        SalaryInput = "0";
        CommissionPctInput = "0";
        Active = true;
        HireDateInput = DateTimeOffset.Now;
        SelectedUser = null;
        StatusMessage = "";
    }

    private void OnSaveEmployee()
    {
        var name = (NameInput ?? "").Trim();
        if (name.Length < 2)
        {
            SetStatus("El nombre del empleado es obligatorio.", "#DC2626");
            return;
        }

        var salaryText = (SalaryInput ?? "").Trim();
        decimal salary = 0m;
        if (salaryText.Length > 0 && (!InputValidator.TryParseMoney(salaryText, out salary, out var salaryError)))
        {
            SetStatus(salaryError, "#DC2626");
            return;
        }

        var pctRaw = (CommissionPctInput ?? "").Trim().Replace(',', '.');
        if (!decimal.TryParse(pctRaw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var pct)
            || pct < 0m || pct > 100m)
        {
            SetStatus("La comisión debe ser un porcentaje entre 0 y 100.", "#DC2626");
            return;
        }

        try
        {
            var employee = SelectedEmployee ?? new Employee();
            employee.Name = name;
            employee.Position = PositionInput?.Trim() ?? "";
            employee.Salary = salary;
            employee.CommissionPct = pct;
            employee.Active = Active;
            employee.HireDate = HireDateInput?.DateTime.Date;
            employee.UserId = SelectedUser?.Id;

            if (SelectedEmployee == null)
            {
                var id = _repo.Add(employee);
                LoadData();
                SelectedEmployee = Employees.FirstOrDefault(e => e.Id == id);
                SetStatus("Empleado registrado.", "#16A34A");
            }
            else
            {
                var id = employee.Id;
                _repo.Update(employee);
                LoadData();
                SelectedEmployee = Employees.FirstOrDefault(e => e.Id == id);
                SetStatus("Empleado actualizado.", "#16A34A");
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnDeleteEmployee()
    {
        if (SelectedEmployee == null) return;
        try
        {
            _repo.Delete(SelectedEmployee.Id);
            SelectedEmployee = null;
            LoadData();
            SetStatus("Empleado eliminado.", "#16A34A");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnAddBonus()
    {
        if (SelectedEmployee == null)
        {
            SetStatus("Seleccione un empleado.", "#D97706");
            return;
        }
        var concept = (BonusConceptInput ?? "").Trim();
        if (concept.Length == 0)
        {
            SetStatus("El concepto del bono es obligatorio.", "#DC2626");
            return;
        }
        if (!InputValidator.TryParseMoney(BonusAmountInput, out var amount, out var error) || amount <= 0)
        {
            SetStatus(error == "" ? "El monto del bono debe ser mayor a 0." : error, "#DC2626");
            return;
        }

        try
        {
            _repo.AddBonus(new Bonus
            {
                EmployeeId = SelectedEmployee.Id,
                Concept = concept,
                Amount = amount,
                Date = (BonusDateInput?.DateTime ?? DateTime.Today).Date,
                Recurring = BonusRecurring
            });
            BonusConceptInput = "";
            BonusAmountInput = "";
            BonusRecurring = false;
            LoadEmployeeDetails(SelectedEmployee.Id);
            BuildPayroll();
            SetStatus("Bono registrado.", "#16A34A");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnDeleteBonus(Bonus? bonus)
    {
        if (bonus == null) return;
        try
        {
            _repo.DeleteBonus(bonus.Id);
            if (SelectedEmployee != null) LoadEmployeeDetails(SelectedEmployee.Id);
            BuildPayroll();
            SetStatus("Bono eliminado.", "#16A34A");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnAddVacation()
    {
        if (SelectedEmployee == null)
        {
            SetStatus("Seleccione un empleado.", "#D97706");
            return;
        }

        var raw = (VacationDaysInput ?? "").Trim().Replace(',', '.');
        if (!decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var days) || days <= 0)
        {
            SetStatus("Los días de vacaciones deben ser mayores a 0.", "#DC2626");
            return;
        }

        var taken = _repo.GetVacations(SelectedEmployee.Id).Sum(v => v.Days);
        var balance = PayrollCalculator.VacationBalance(
            SelectedEmployee.HireDate ?? SelectedEmployee.CreatedAt, taken, DateTime.Today);

        if (days > balance)
        {
            SetStatus($"No hay saldo suficiente. Saldo disponible: {balance:0.##} días.", "#DC2626");
            return;
        }

        try
        {
            _repo.AddVacation(new Vacation
            {
                EmployeeId = SelectedEmployee.Id,
                Days = days,
                TakenDate = (VacationDateInput?.DateTime ?? DateTime.Today).Date,
                Note = VacationNoteInput?.Trim() ?? ""
            });
            VacationDaysInput = "1";
            VacationNoteInput = "";
            LoadEmployeeDetails(SelectedEmployee.Id);
            BuildPayroll();
            SetStatus("Vacaciones registradas.", "#16A34A");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnDeleteVacation(Vacation? vacation)
    {
        if (vacation == null) return;
        try
        {
            _repo.DeleteVacation(vacation.Id);
            if (SelectedEmployee != null) LoadEmployeeDetails(SelectedEmployee.Id);
            BuildPayroll();
            SetStatus("Registro de vacaciones eliminado.", "#16A34A");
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
