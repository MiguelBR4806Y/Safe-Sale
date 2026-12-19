using System;
using Avalonia.Controls;
using SS.Dialogs;
using SS.Models;
using SS.ViewModels;

namespace SS.Views;

public partial class RecordsView : UserControl
{
    private RecordsViewModel? _viewModel;

    public RecordsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel != null)
            _viewModel.AnnulRequested -= OnAnnulRequested;

        if (DataContext is RecordsViewModel vm)
        {
            _viewModel = vm;
            _viewModel.AnnulRequested += OnAnnulRequested;
        }
    }

    private async void OnAnnulRequested(Sale sale)
    {
        try
        {
            var window = TopLevel.GetTopLevel(this) as Window;
            if (window == null || _viewModel == null) return;

            var dialog = new ReasonDialog(
                $"¿Anular la venta #{sale.Id} por ${sale.Total:F2}?\nSe revertirá el stock y el crédito asociado.");
            var confirmed = await dialog.ShowDialog<bool?>(window);
            if (confirmed == true)
                _viewModel.ConfirmAnnul(sale, dialog.Reason);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[RecordsView] {ex.Message}");
        }
    }
}
