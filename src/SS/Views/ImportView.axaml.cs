using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SS.ViewModels;

namespace SS.Views;

public partial class ImportView : UserControl
{
    public ImportView()
    {
        InitializeComponent();
        OpenFileButton.Click += OnOpenFileClick;
    }

    private async void OnOpenFileClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;

            var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Seleccionar archivo CSV",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Archivo CSV") { Patterns = new[] { "*.csv", "*.txt" } }
                }
            });

            var file = files.FirstOrDefault();
            if (file == null) return;

            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            var text = await reader.ReadToEndAsync();

            if (DataContext is ImportViewModel vm)
            {
                var path = file.TryGetLocalPath() ?? file.Name;
                vm.LoadFileText(text, path);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[ImportView] {ex.Message}");
        }
    }
}
