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

public partial class ClientsViewModel : ViewModelBase
{
    private readonly ClientRepository _repo;
    private readonly int _userId;

    [ObservableProperty]
    private ObservableCollection<Client> _clients = new();

    [ObservableProperty]
    private Client? _selectedClient;

    [ObservableProperty]
    private string _nameInput = "";

    [ObservableProperty]
    private string _phoneInput = "";

    [ObservableProperty]
    private string _emailInput = "";

    [ObservableProperty]
    private string _creditLimitInput = "0";

    [ObservableProperty]
    private string _paymentInput = "";

    [ObservableProperty]
    private ObservableCollection<Sale> _history = new();

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public bool IsEditing => SelectedClient != null;
    public string FormTitle => IsEditing ? $"Editar cliente #{SelectedClient!.Id}" : "Nuevo cliente";
    public bool HasSelectedClient => SelectedClient != null;
    public string CreditSummary => SelectedClient == null
        ? "Seleccione un cliente"
        : $"Límite: {SelectedClient.CreditLimitLabel} · Usado: {SelectedClient.CreditUsedLabel} · Disponible: {SelectedClient.CreditAvailableLabel}";
    public string ClientCodeLabel => SelectedClient == null ? "El código se genera automáticamente" : $"Código: {SelectedClient.Code}";

    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand NewCommand { get; }
    public ICommand AddPaymentCommand { get; }
    public ICommand RefreshCommand { get; }

    public ClientsViewModel(string connectionString, User user)
    {
        _repo = new ClientRepository(connectionString);
        _userId = user.Id;
        SaveCommand = new RelayCommand(OnSave);
        DeleteCommand = new RelayCommand(OnDelete);
        NewCommand = new RelayCommand(OnNew);
        AddPaymentCommand = new RelayCommand(OnAddPayment);
        RefreshCommand = new RelayCommand(LoadData);
        LoadData();
    }

    public void LoadData()
    {
        var selectedId = SelectedClient?.Id;
        Clients = _repo.GetAll();
        if (selectedId.HasValue)
            SelectedClient = Clients.FirstOrDefault(c => c.Id == selectedId.Value);
    }

    partial void OnSelectedClientChanged(Client? value)
    {
        if (value != null)
        {
            NameInput = value.Name;
            PhoneInput = value.Phone;
            EmailInput = value.Email;
            CreditLimitInput = value.CreditLimit.ToString("0.##", CultureInfo.InvariantCulture);
            History = _repo.GetSales(value.Id);
        }
        else
        {
            History = new ObservableCollection<Sale>();
        }
        PaymentInput = "";
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(HasSelectedClient));
        OnPropertyChanged(nameof(CreditSummary));
        OnPropertyChanged(nameof(ClientCodeLabel));
    }

    private void OnNew()
    {
        SelectedClient = null;
        NameInput = "";
        PhoneInput = "";
        EmailInput = "";
        CreditLimitInput = "0";
        PaymentInput = "";
        StatusMessage = "";
    }

    private void OnSave()
    {
        var name = (NameInput ?? "").Trim();
        if (name.Length < 2)
        {
            SetStatus("El nombre del cliente es obligatorio.", "#DC2626");
            return;
        }

        var limitText = (CreditLimitInput ?? "").Trim();
        decimal limit = 0m;
        if (limitText.Length > 0 && !InputValidator.TryParseMoney(limitText, out limit, out var limitError))
        {
            SetStatus(limitError, "#DC2626");
            return;
        }

        try
        {
            if (SelectedClient == null)
            {
                var client = new Client
                {
                    Name = name,
                    Phone = PhoneInput?.Trim() ?? "",
                    Email = EmailInput?.Trim() ?? "",
                    CreditLimit = limit
                };
                var id = _repo.Add(client);
                LoadData();
                SelectedClient = Clients.FirstOrDefault(c => c.Id == id);
                SetStatus($"Cliente creado con código {SelectedClient?.Code}.", "#16A34A");
            }
            else
            {
                var id = SelectedClient.Id;
                SelectedClient.Name = name;
                SelectedClient.Phone = PhoneInput?.Trim() ?? "";
                SelectedClient.Email = EmailInput?.Trim() ?? "";
                SelectedClient.CreditLimit = limit;
                _repo.Update(SelectedClient);
                LoadData();
                SelectedClient = Clients.FirstOrDefault(c => c.Id == id);
                SetStatus("Cliente actualizado.", "#16A34A");
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnDelete()
    {
        if (SelectedClient == null) return;
        try
        {
            _repo.Delete(SelectedClient.Id);
            SelectedClient = null;
            LoadData();
            SetStatus("Cliente eliminado.", "#16A34A");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnAddPayment()
    {
        if (SelectedClient == null)
        {
            SetStatus("Seleccione un cliente.", "#D97706");
            return;
        }

        if (!InputValidator.TryParseMoney(PaymentInput, out var amount, out var error))
        {
            SetStatus(error, "#DC2626");
            return;
        }
        if (amount <= 0)
        {
            SetStatus("El abono debe ser mayor a 0.", "#DC2626");
            return;
        }

        try
        {
            var id = SelectedClient.Id;
            _repo.AddPayment(id, amount, _userId);
            LoadData();
            SelectedClient = Clients.FirstOrDefault(c => c.Id == id);
            SetStatus($"Abono de ${amount:F2} registrado.", "#16A34A");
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
