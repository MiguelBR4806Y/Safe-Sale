using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SS.Data;
using SS.Models;

namespace SS.ViewModels;

public partial class SuppliersViewModel : ViewModelBase
{
    private readonly SupplierRepository _repo;

    [ObservableProperty]
    private ObservableCollection<Supplier> _suppliers = new();

    [ObservableProperty]
    private Supplier? _selectedSupplier;

    [ObservableProperty]
    private string _nameInput = "";

    [ObservableProperty]
    private string _contactInput = "";

    [ObservableProperty]
    private string _emailInput = "";

    [ObservableProperty]
    private string _phoneInput = "";

    [ObservableProperty]
    private bool _active = true;

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _statusColor = "#2563EB";

    public bool IsEditing => SelectedSupplier != null;
    public string FormTitle => IsEditing ? $"Editar proveedor #{SelectedSupplier!.Id}" : "Nuevo proveedor";

    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand NewCommand { get; }
    public ICommand RefreshCommand { get; }

    public SuppliersViewModel(string connectionString)
    {
        _repo = new SupplierRepository(connectionString);
        SaveCommand = new RelayCommand(OnSave);
        DeleteCommand = new RelayCommand(OnDelete);
        NewCommand = new RelayCommand(OnNew);
        RefreshCommand = new RelayCommand(LoadData);
        LoadData();
    }

    public void LoadData()
    {
        var selectedId = SelectedSupplier?.Id;
        Suppliers = _repo.GetAll();
        if (selectedId.HasValue)
            SelectedSupplier = Suppliers.FirstOrDefault(s => s.Id == selectedId.Value);
    }

    partial void OnSelectedSupplierChanged(Supplier? value)
    {
        if (value != null)
        {
            NameInput = value.Name;
            ContactInput = value.Contact;
            EmailInput = value.Email;
            PhoneInput = value.Phone;
            Active = value.Active;
        }
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
    }

    private void OnNew()
    {
        SelectedSupplier = null;
        NameInput = "";
        ContactInput = "";
        EmailInput = "";
        PhoneInput = "";
        Active = true;
        StatusMessage = "";
    }

    private void OnSave()
    {
        var name = (NameInput ?? "").Trim();
        if (name.Length < 2)
        {
            SetStatus("El nombre del proveedor es obligatorio.", "#DC2626");
            return;
        }

        try
        {
            var supplier = SelectedSupplier ?? new Supplier();
            supplier.Name = name;
            supplier.Contact = ContactInput?.Trim() ?? "";
            supplier.Email = EmailInput?.Trim() ?? "";
            supplier.Phone = PhoneInput?.Trim() ?? "";
            supplier.Active = Active;

            if (SelectedSupplier == null)
            {
                _repo.Add(supplier);
                LoadData();
                SetStatus("Proveedor creado.", "#16A34A");
            }
            else
            {
                var id = supplier.Id;
                _repo.Update(supplier);
                LoadData();
                SelectedSupplier = Suppliers.FirstOrDefault(s => s.Id == id);
                SetStatus("Proveedor actualizado.", "#16A34A");
            }
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, "#DC2626");
        }
    }

    private void OnDelete()
    {
        if (SelectedSupplier == null) return;
        try
        {
            _repo.Delete(SelectedSupplier.Id);
            SelectedSupplier = null;
            LoadData();
            SetStatus("Proveedor eliminado o desactivado.", "#16A34A");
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
