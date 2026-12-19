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

public partial class UsersViewModel : ViewModelBase
{
    private readonly UserRepository _repo;

    [ObservableProperty]
    private ObservableCollection<User> _users = new();

    [ObservableProperty]
    private User? _selectedUser;

    [ObservableProperty]
    private string _usernameInput = "";

    [ObservableProperty]
    private string _passwordInput = "";

    [ObservableProperty]
    private string _commissionPctInput = "0";

    [ObservableProperty]
    private bool _canVentas = true;

    [ObservableProperty]
    private bool _canContabilidad;

    [ObservableProperty]
    private bool _canRrhh;

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public bool IsEditing => SelectedUser != null;
    public bool IsSelectedAdmin => SelectedUser?.Role == "admin";
    public string FormTitle => IsEditing ? $"Editar usuario #{SelectedUser!.Id}" : "Nuevo usuario";
    public string PasswordHint => IsEditing
        ? "Dejar vacío para conservar la contraseña actual"
        : "Contraseña obligatoria (mínimo 6 caracteres)";
    public string ModulesHint => IsSelectedAdmin
        ? "El administrador tiene acceso a todos los módulos."
        : "Módulos habilitados para esta cuenta.";

    public ICommand SaveCommand { get; }
    public ICommand NewCommand { get; }
    public ICommand RefreshCommand { get; }

    public UsersViewModel(string connectionString)
    {
        _repo = new UserRepository(connectionString);
        SaveCommand = new RelayCommand(OnSave);
        NewCommand = new RelayCommand(OnNew);
        RefreshCommand = new RelayCommand(LoadData);
        LoadData();
    }

    public void LoadData()
    {
        var selectedId = SelectedUser?.Id;
        Users = _repo.GetAll();
        if (selectedId.HasValue)
            SelectedUser = Users.FirstOrDefault(u => u.Id == selectedId.Value);
    }

    partial void OnSelectedUserChanged(User? value)
    {
        if (value != null)
        {
            UsernameInput = value.Username;
            PasswordInput = "";
            CommissionPctInput = value.CommissionPct.ToString("0.##", CultureInfo.InvariantCulture);
            var modules = (value.Modules ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            CanVentas = value.Role == "admin" || modules.Contains("ventas", StringComparer.OrdinalIgnoreCase);
            CanContabilidad = value.Role == "admin" || modules.Contains("contabilidad", StringComparer.OrdinalIgnoreCase);
            CanRrhh = value.Role == "admin" || modules.Contains("rrhh", StringComparer.OrdinalIgnoreCase);
        }
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsSelectedAdmin));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(PasswordHint));
        OnPropertyChanged(nameof(ModulesHint));
    }

    private void OnNew()
    {
        SelectedUser = null;
        UsernameInput = "";
        PasswordInput = "";
        CommissionPctInput = "0";
        CanVentas = true;
        CanContabilidad = false;
        CanRrhh = false;
        StatusMessage = "";
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsSelectedAdmin));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(PasswordHint));
        OnPropertyChanged(nameof(ModulesHint));
    }

    private void OnSave()
    {
        if (!UserValidator.TryValidateUsername(UsernameInput, out var username, out var usernameError))
        {
            SetStatus(usernameError, "#DC2626");
            return;
        }

        var password = PasswordInput ?? "";
        var isNew = SelectedUser == null;
        if (isNew || password.Length > 0)
        {
            if (password.Length > 0 || isNew)
            {
                if (!UserValidator.TryValidatePassword(password, password, out var passwordError))
                {
                    SetStatus(passwordError, "#DC2626");
                    return;
                }
            }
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
            if (isNew)
            {
                if (password.Length == 0)
                {
                    SetStatus("La contraseña es obligatoria para un usuario nuevo.", "#DC2626");
                    return;
                }

                var user = new User
                {
                    Username = username,
                    PasswordHash = PasswordHasher.HashPassword(password),
                    Role = "cashier",
                    Modules = BuildModules(),
                    CommissionPct = pct
                };
                _repo.Add(user);
                LoadData();
                SelectedUser = Users.FirstOrDefault(u => u.Id == user.Id);
                SetStatus($"Usuario {username} creado.", "#16A34A");
            }
            else
            {
                var user = SelectedUser!;
                user.Username = username;
                if (password.Length > 0)
                    user.PasswordHash = PasswordHasher.HashPassword(password);
                user.CommissionPct = pct;
                user.Modules = user.Role == "admin" ? "ventas,contabilidad,rrhh" : BuildModules();
                _repo.Update(user);
                var id = user.Id;
                LoadData();
                SelectedUser = Users.FirstOrDefault(u => u.Id == id);
                SetStatus("Usuario actualizado.", "#16A34A");
            }
        }
        catch (Exception ex) when (DbErrors.IsDuplicateKey(ex))
        {
            SetStatus($"Ya existe un usuario con el nombre {username}.", "#DC2626");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private string BuildModules()
    {
        var modules = new System.Collections.Generic.List<string>();
        if (CanVentas) modules.Add("ventas");
        if (CanContabilidad) modules.Add("contabilidad");
        if (CanRrhh) modules.Add("rrhh");
        return modules.Count > 0 ? string.Join(",", modules) : "ventas";
    }

    private void SetStatus(string message, string color)
    {
        StatusMessage = message;
        StatusColor = color;
    }
}
