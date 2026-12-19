using System;
using Avalonia.Controls;
using SS.Dialogs;
using SS.Models;
using SS.ViewModels;

namespace SS.Views;

public partial class PurchasesView : UserControl
{
    private PurchasesViewModel? _viewModel;

    public PurchasesView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel != null)
            _viewModel.AnnulRequested -= OnAnnulRequested;

        if (DataContext is PurchasesViewModel vm)
        {
            _viewModel = vm;
            _viewModel.AnnulRequested += OnAnnulRequested;
        }
    }

    private async void OnAnnulRequested(Purchase purchase)
    {
        var window = TopLevel.GetTopLevel(this) as Window;
        if (window == null || _viewModel == null) return;

        var dialog = new ConfirmDialog($"¿Anular la compra #{purchase.Id}?\nSe revertirá el stock y se eliminará el gasto asociado.");
        var confirmed = await dialog.ShowDialog<bool?>(window);
        if (confirmed == true)
            _viewModel.ConfirmAnnul(purchase);
    }
}
