using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SS.Data;
using SS.Models;
using SS.Services;

namespace SS.ViewModels;

public partial class ActivityViewModel : ViewModelBase
{
    private readonly AuditRepository _repo;

    [ObservableProperty]
    private ObservableCollection<AuditEvent> _events = new();

    [ObservableProperty]
    private string _selectedKind = "Todas";

    [ObservableProperty]
    private string _searchText = "";

    [ObservableProperty]
    private string _countLabel = "0 eventos";

    public string[] Kinds { get; } =
    {
        "Todas", "venta_creada", "venta_anulada", "producto", "cliente_creado", "abono_credito",
        "compra_registrada", "compra_anulada", "gasto_creado", "promocion_creada",
        "proveedor_creado", "empleado_creado", "importacion_confirmada", "recepcion_confirmada"
    };

    public ICommand RefreshCommand { get; }
    public ICommand ExportCommand { get; }

    public ActivityViewModel(string connectionString)
    {
        _repo = new AuditRepository(connectionString);
        RefreshCommand = new RelayCommand(LoadData);
        ExportCommand = new RelayCommand(OnExport);
        LoadData();
    }

    partial void OnSelectedKindChanged(string value) => LoadData();

    public void LoadData()
    {
        var kind = SelectedKind == "Todas" ? null : SelectedKind;
        Events = _repo.GetAll(500, kind, SearchText);
        CountLabel = $"{Events.Count} eventos";
    }

    private void OnExport()
    {
        var content = CsvImportService.BuildFailedReportCsv(Events.Select(e => new CsvImportRow
        {
            Line = e.Id,
            Field = e.Kind,
            SourceValue = e.UserName,
            Error = e.Detail,
            Suggestion = e.DateLabel
        }));
        var path = CsvImportService.WriteToExports($"actividad-{System.DateTime.Now:yyyyMMdd-HHmmss}.csv", content);
        AppPaths.OpenInShell(path);
    }
}
