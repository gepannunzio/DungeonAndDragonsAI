using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Audio;
using DndAi.Core.Characters;

namespace DndAi.Core.ViewModels;

/// <summary>
/// Something written the DM just gave the player's character, shown as a sealed letter over the chat: «Leer» breaks the seal
/// and unfolds it, «Después» puts it away (it stays in the story tab of the sheet either way). Letters that come together
/// wait their turn. Only live ones arrive: replaying a campaign never shows a letter again.
/// </summary>
public sealed partial class LetterTrayViewModel : ObservableObject
{
    /// <summary>More than this waiting is the DM overdoing it; the rest are in the story tab anyway.</summary>
    public const int MaxWaiting = 6;

    private readonly Queue<Handout> _waiting = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLetter), nameof(Addressee))]
    private Handout? _letter;

    /// <summary>Whether the letter is open (unfolded) rather than sealed.</summary>
    [ObservableProperty]
    private bool _isOpen;

    public bool HasLetter => Letter is not null;

    /// <summary>How many more letters wait after this one.</summary>
    public int MoreWaiting => _waiting.Count;

    public bool HasMoreWaiting => _waiting.Count > 0;

    /// <summary>"Para Lira", or "Para el grupo".</summary>
    public string Addressee => Letter is null ? "" : Letter.IsForEveryone ? "Para el grupo" : "Para " + Letter.To;

    /// <summary>A letter that just reached the player: it shows sealed, or waits behind the one showing.</summary>
    public void Arrive(Handout handout)
    {
        if (Letter is null)
        {
            IsOpen = false;
            Letter = handout;
        }
        else if (_waiting.Count < MaxWaiting)
        {
            _waiting.Enqueue(handout);
        }
        Changed();
    }

    /// <summary>The same letters again, as they are now (a joined player's copy gets its picture once it reached this PC).</summary>
    public void Refresh(IEnumerable<Handout> handouts)
    {
        var now = handouts.ToList();
        Handout Fresh(Handout old) => now.FirstOrDefault(h => Same(h, old)) ?? old;
        if (Letter is { } letter)
            Letter = Fresh(letter);
        if (_waiting.Count == 0)
            return;
        var waiting = _waiting.Select(Fresh).ToList();
        _waiting.Clear();
        foreach (var handout in waiting)
            _waiting.Enqueue(handout);
    }

    private static bool Same(Handout a, Handout b) => a.Title == b.Title && a.Text == b.Text && a.To == b.To && a.Image == b.Image;

    /// <summary>Breaks the seal: the letter unfolds over the chat.</summary>
    [RelayCommand]
    private void Read()
    {
        if (Letter is null || IsOpen)
            return;
        IsOpen = true;
        Sfx.Play(SoundEffect.Page);
    }

    /// <summary>Puts the letter away (it stays in the story tab) and shows the next one waiting.</summary>
    [RelayCommand]
    private void PutAway()
    {
        IsOpen = false;
        Letter = _waiting.Count > 0 ? _waiting.Dequeue() : null;
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(MoreWaiting));
        OnPropertyChanged(nameof(HasMoreWaiting));
    }
}
