using System;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SS.Models;

public partial class ChatMessage : ObservableObject
{
    private string _role = "ai";
    private string _text = "";
    private DateTime _createdAt = DateTime.Now;

    public string Role
    {
        get => _role;
        set
        {
            SetProperty(ref _role, value);
            OnPropertyChanged(nameof(IsUser));
            OnPropertyChanged(nameof(SenderLabel));
        }
    }

    public string Text { get => _text; set => SetProperty(ref _text, value); }

    public DateTime CreatedAt
    {
        get => _createdAt;
        set
        {
            SetProperty(ref _createdAt, value);
            OnPropertyChanged(nameof(TimeLabel));
        }
    }

    public bool IsUser => string.Equals(Role, "user", StringComparison.OrdinalIgnoreCase);
    public string SenderLabel => IsUser ? "Tú" : "Savia";
    public string TimeLabel => CreatedAt.ToString("HH:mm");
}

public class ReplenishItem
{
    public string Name { get; init; } = "";
    public string Badge { get; init; } = "";
    public bool IsDanger { get; init; }
}

public class BestDayItem
{
    public string Day { get; init; } = "";
    public string TotalLabel { get; init; } = "";
}

public class SuggestionItem
{
    public string Text { get; init; } = "";
    public ICommand Command { get; init; } = null!;
}
