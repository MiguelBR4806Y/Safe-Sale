using System;
using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using SS.ViewModels;

namespace SS.Views;

public partial class AiView : UserControl
{
    private AiViewModel? _viewModel;

    public AiView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        QuestionBox.KeyDown += OnQuestionKeyDown;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel != null)
            _viewModel.Messages.CollectionChanged -= OnMessagesChanged;

        _viewModel = DataContext as AiViewModel;

        if (_viewModel != null)
            _viewModel.Messages.CollectionChanged += OnMessagesChanged;
    }

    private void OnMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
            Dispatcher.UIThread.Post(() => ChatScroll.ScrollToEnd(), DispatcherPriority.Background);
    }

    private void OnQuestionKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;

        if (_viewModel?.AskCommand is { } command && command.CanExecute(null))
        {
            command.Execute(null);
            e.Handled = true;
        }
    }
}
