using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class Supplier : ObservableObject
{
    private int _id;
    private string _name = string.Empty;
    private string _contact = string.Empty;
    private string _email = string.Empty;
    private string _phone = string.Empty;
    private bool _active = true;
    private DateTime _createdAt = DateTime.Now;

    public int Id { get => _id; set => SetProperty(ref _id, value); }
    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Contact { get => _contact; set => SetProperty(ref _contact, value); }
    public string Email { get => _email; set => SetProperty(ref _email, value); }
    public string Phone { get => _phone; set => SetProperty(ref _phone, value); }
    public bool Active { get => _active; set { SetProperty(ref _active, value); OnPropertyChanged(nameof(ActiveLabel)); } }
    public DateTime CreatedAt { get => _createdAt; set => SetProperty(ref _createdAt, value); }

    public string ActiveLabel => Active ? "Activo" : "Inactivo";
    public string DisplayLabel => $"{Name}";
}
