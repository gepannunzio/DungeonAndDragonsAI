using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

/// <summary>The player's own rulebooks in Configuración: import (the file dialog lives in the view), list and remove.</summary>
public sealed partial class ManualsViewModel : ObservableObject
{
    private readonly ManualLibrary _library;

    public ManualsViewModel(ManualLibrary library)
    {
        _library = library;
        Refresh();
    }

    public ObservableCollection<ManualInfo> Manuals { get; } = [];

    public bool HasManuals => Manuals.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand), nameof(RemoveCommand))]
    private bool _isImporting;

    [ObservableProperty]
    private string _status = "";

    /// <summary>Imports the files one by one; a file that fails is reported and the rest go on.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task ImportAsync(IReadOnlyList<string>? paths)
    {
        if (paths is not { Count: > 0 })
            return;
        IsImporting = true;
        var problems = new List<string>();
        var done = 0;
        try
        {
            foreach (var path in paths)
            {
                var name = Path.GetFileName(path);
                Status = $"Importando «{name}»…";
                var progress = new Progress<(int Page, int Pages)>(p => Status = $"Importando «{name}»: página {p.Page} de {p.Pages}…");
                try
                {
                    await _library.ImportAsync(path, progress);
                    done++;
                }
                catch (ManualImportException e)
                {
                    problems.Add(e.Message);
                }
                catch (IOException e)
                {
                    problems.Add($"No pude leer o guardar «{name}»: {e.Message}");
                }
                catch (UnauthorizedAccessException)
                {
                    problems.Add($"No tengo permiso para leer «{name}».");
                }
            }
        }
        finally
        {
            IsImporting = false;
            Refresh();
        }

        var summary = done switch
        {
            0 => "",
            1 => "Listo: el DM ya puede consultar el manual en las campañas 5.5e.",
            _ => $"Listo: {done} manuales importados. El DM ya los puede consultar en las campañas 5.5e.",
        };
        Status = string.Join(" ", problems.Prepend(summary).Where(s => s.Length > 0));
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Remove(ManualInfo? manual)
    {
        if (manual is null)
            return;
        try
        {
            _library.Remove(manual.FileName);
            Status = $"Saqué «{manual.Title}».";
        }
        catch (IOException e)
        {
            Status = $"No pude borrar «{manual.Title}»: {e.Message}";
        }
        Refresh();
    }

    private bool CanEdit() => !IsImporting;

    private void Refresh()
    {
        Manuals.Clear();
        foreach (var manual in _library.List())
            Manuals.Add(manual);
        OnPropertyChanged(nameof(HasManuals));
    }
}
