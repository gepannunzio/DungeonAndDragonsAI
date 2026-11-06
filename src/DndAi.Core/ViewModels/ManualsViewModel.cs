using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Rules;

namespace DndAi.Core.ViewModels;

/// <summary>One book in the library list: its kind and edition can be changed in place.</summary>
public sealed partial class BookViewModel : ObservableObject
{
    private readonly Action<BookViewModel> _changed;
    private bool _loading = true;

    public BookViewModel(ManualInfo book, Action<BookViewModel> changed)
    {
        Book = book;
        _changed = changed;
        _kind = ManualsViewModel.KindOptions.First(k => k.Value == book.Kind);
        _edition = ManualsViewModel.EditionOptions.First(e => e.Value == book.Edition);
        _loading = false;
    }

    public ManualInfo Book { get; private set; }

    public string Title => Book.Title;

    public string Size => Book.Bytes >= 1_000_000 ? $"{Book.Bytes / 1_000_000.0:0.#} MB" : $"{Math.Max(1, Book.Bytes / 1000)} KB";

    [ObservableProperty]
    private Option<BookKind> _kind;

    [ObservableProperty]
    private Option<BookEdition> _edition;

    partial void OnKindChanged(Option<BookKind> value) => Changed();

    partial void OnEditionChanged(Option<BookEdition> value) => Changed();

    private void Changed()
    {
        if (_loading || Kind is null || Edition is null)
            return;
        Book = Book with { Kind = Kind.Value, Edition = Edition.Value };
        _changed(this);
    }
}

/// <summary>
/// The player's library in Configuración: import books or whole folders (the file and folder dialogs live in the view), say
/// what each book is, and remove them. Every Claude in the app reads them: the DM, the table's assistant and the campaign planner.
/// </summary>
public sealed partial class ManualsViewModel : ObservableObject
{
    public static IReadOnlyList<Option<BookKind>> KindOptions { get; } =
    [
        new(BookKind.Rules, "Reglas"),
        new(BookKind.DmAdvice, "Consejos para el DM"),
        new(BookKind.Monsters, "Monstruos"),
        new(BookKind.Items, "Objetos y tesoros"),
        new(BookKind.Adventure, "Aventura"),
        new(BookKind.Setting, "Ambientación"),
        new(BookKind.Other, "Otro"),
    ];

    public static IReadOnlyList<Option<BookEdition>> EditionOptions { get; } =
    [
        new(BookEdition.Any, "Cualquier edición"),
        new(BookEdition.Classic2014, "5e (2014)"),
        new(BookEdition.Revised2024, "5.5e (2024)"),
    ];

    private readonly ManualLibrary _library;

    public ManualsViewModel(ManualLibrary library)
    {
        _library = library;
        Refresh();
    }

    public ObservableCollection<BookViewModel> Manuals { get; } = [];

    public bool HasManuals => Manuals.Count > 0;

    /// <summary>Whether scanned PDFs are read with Windows' text recognition.</summary>
    public bool CanReadScans => _library.CanReadScans;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand), nameof(ImportFolderCommand), nameof(RemoveCommand))]
    private bool _isImporting;

    [ObservableProperty]
    private string _status = "";

    private CancellationTokenSource? _cancel;

    /// <summary>Imports the files one by one; a file that fails is reported and the rest go on.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private Task ImportAsync(IReadOnlyList<string>? paths) =>
        paths is { Count: > 0 } ? RunAsync(paths.Select(p => (p, (string?)null)).ToList(), skipKnown: false) : Task.CompletedTask;

    /// <summary>Imports every PDF, .md and .txt in a folder and its subfolders, skipping the books already in the library.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private Task ImportFolderAsync(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
            return Task.CompletedTask;
        var files = ManualLibrary.FilesIn(folder);
        if (files.Count == 0)
        {
            Status = "Esa carpeta no tiene PDF, .md ni .txt.";
            return Task.CompletedTask;
        }
        return RunAsync(files.Select(f => (f, (string?)Path.GetRelativePath(folder, Path.GetDirectoryName(f) ?? folder))).ToList(), skipKnown: true);
    }

    /// <summary>Stops a long import after the book it is on.</summary>
    [RelayCommand]
    private void StopImport() => _cancel?.Cancel();

    private async Task RunAsync(IReadOnlyList<(string Path, string? Folder)> files, bool skipKnown)
    {
        IsImporting = true;
        _cancel = new CancellationTokenSource();
        var problems = new List<string>();
        var done = 0;
        var skipped = 0;
        var stopped = false;
        try
        {
            for (var i = 0; i < files.Count; i++)
            {
                var (path, folder) = files[i];
                var name = Path.GetFileName(path);
                if (skipKnown && _library.Has(path))
                {
                    skipped++;
                    continue;
                }
                var count = files.Count > 1 ? $" ({i + 1} de {files.Count})" : "";
                Status = $"Importando «{name}»{count}…";
                var progress = new Progress<(int Page, int Pages)>(p => Status = $"Importando «{name}»{count}: página {p.Page} de {p.Pages}…");
                try
                {
                    await _library.ImportAsync(path, progress, _cancel.Token, folder);
                    done++;
                }
                catch (OperationCanceledException)
                {
                    stopped = true;
                    break;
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
            _cancel.Dispose();
            _cancel = null;
            Refresh();
        }

        var summary = done switch
        {
            0 => "",
            1 => "Listo: el DM y el asistente ya pueden consultar el libro.",
            _ => $"Listo: {done} libros importados. El DM y el asistente ya los pueden consultar.",
        };
        if (skipped > 0)
            summary += $" {skipped} ya estaban.";
        if (stopped)
            summary += " Paré la importación; volvé a importar la carpeta para seguir.";
        Status = string.Join(" ", problems.Prepend(summary.Trim()).Where(s => s.Length > 0));
    }

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Remove(BookViewModel? book)
    {
        if (book is null)
            return;
        try
        {
            _library.Remove(book.Book.FileName);
            Status = $"Saqué «{book.Title}».";
        }
        catch (IOException e)
        {
            Status = $"No pude borrar «{book.Title}»: {e.Message}";
        }
        Refresh();
    }

    private void Classify(BookViewModel book)
    {
        try
        {
            _library.Classify(book.Book.FileName, book.Book.Kind, book.Book.Edition);
        }
        catch (IOException e)
        {
            Status = $"No pude guardar el tipo de «{book.Title}»: {e.Message}";
        }
    }

    private bool CanEdit() => !IsImporting;

    private void Refresh()
    {
        Manuals.Clear();
        foreach (var manual in _library.List())
            Manuals.Add(new BookViewModel(manual, Classify));
        OnPropertyChanged(nameof(HasManuals));
    }
}
