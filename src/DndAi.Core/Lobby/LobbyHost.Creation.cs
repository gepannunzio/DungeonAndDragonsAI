using DndAi.Core.Campaigns;
using DndAi.Core.Dm;

namespace DndAi.Core.Lobby;

/// <summary>
/// What the participant who will run a new campaign a person runs asks the host's new campaign form to do, from their app:
/// "settings" (the campaign's fields as they are now, <see cref="Settings"/>), "create" (make the campaign, with Claude's
/// plan when <see cref="Plan"/>) or "release" (the host sets it up again).
/// </summary>
public sealed record LobbyCreationCommand(string Action, CampaignSettings? Settings = null, bool Plan = true);

/// <summary>Why the host's form could not do it, or the problems that keep the campaign from being made.</summary>
public sealed record LobbyCreationResult(string? Error = null, IReadOnlyList<string>? Problems = null);

/// <summary>
/// What the participant who sets up the new campaign sees: the campaign's fields as the host's form has them, who is making
/// which character, whether Claude can draft the plan on the host's PC, and whether the host's PC is making the campaign now.
/// </summary>
public sealed record LobbyCreationView(CampaignSettings Settings, IReadOnlyList<string> Party, bool CanPlan, bool Busy);

public sealed partial class LobbyHost
{
    /// <summary>The participant who sets up the new campaign from their app, and will run it; null when the host does.</summary>
    private string? _creatorId;

    private IReadOnlyList<string> _creationParty = [];

    private bool _creationCanPlan;

    private bool _creationBusy;

    /// <summary>The longest name and premise a participant may give a new campaign.</summary>
    public const int MaxCampaignName = 80;

    public const int MaxPremise = 2000;

    /// <summary>Does what the participant who sets up the campaign asks. Set by the new campaign form that owns the room.</summary>
    public Func<LobbyCreationCommand, CancellationToken, Task<LobbyCreationResult>>? CreationHandler { get; set; }

    /// <summary>The name of the participant who sets up the new campaign, or null when the host does.</summary>
    public string? Creator
    {
        get
        {
            lock (_gate)
                return CreatorLocked()?.Name;
        }
    }

    private Participant? CreatorLocked() =>
        _creatorId is null || _stage != LobbyStage.Creating ? null : _participants.FirstOrDefault(p => p.Id == _creatorId);

    private bool IsCreator(Participant p) => _creatorId is not null && p.Id == _creatorId && _stage == LobbyStage.Creating;

    /// <summary>
    /// While a new campaign a person runs is set up, the page that owns the room hands the campaign's fields (and the DM's role
    /// once it starts) to a participant, or with null takes them back for the host. Returns why not, or null.
    /// </summary>
    public string? SetCreator(object owner, string? participantId)
    {
        lock (_gate)
        {
            if (_stage != LobbyStage.Creating || _owner != owner)
                return "La sala no está armando esta campaña.";
            if (participantId == _creatorId)
                return null;
            if (participantId is not null)
            {
                if (_participants.FirstOrDefault(p => p.Id == participantId) is not { } chosen || chosen.IsHostPlayer)
                    return "Ese jugador ya no está en la sala.";
                // The DM plays no character: the one they sent stays out of the party.
                chosen.Submitted = null;
            }
            _creatorId = participantId;
            Bump();
        }
        Changed?.Invoke();
        return null;
    }

    /// <summary>What the participant who sets up the campaign sees of the party and of the host's PC; the form publishes it on every change.</summary>
    public void PublishCreation(object owner, IReadOnlyList<string> party, bool canPlan, bool busy)
    {
        lock (_gate)
        {
            if (_stage != LobbyStage.Creating || _owner != owner)
                return;
            if (party.SequenceEqual(_creationParty) && canPlan == _creationCanPlan && busy == _creationBusy)
                return;
            _creationParty = party.ToList();
            _creationCanPlan = canPlan;
            _creationBusy = busy;
            Bump();
        }
        Changed?.Invoke();
    }

    private LobbyCreationView? CreationViewFor(Participant p) =>
        IsCreator(p) && _settings is { } settings ? new LobbyCreationView(settings, _creationParty, _creationCanPlan, _creationBusy) : null;

    /// <summary>
    /// A command from the participant who sets up the new campaign. Only that participant may send them, and every text they
    /// write passes the same guard as the players' lines, since the DM and Claude read the campaign's settings.
    /// </summary>
    public async Task<LobbyCreationResult> CreationCommandAsync(string? token, LobbyCreationCommand? command, CancellationToken cancellationToken = default)
    {
        Func<LobbyCreationCommand, CancellationToken, Task<LobbyCreationResult>>? handler;
        lock (_gate)
        {
            if (Find(token) is not { } participant)
                return new(GoneError);
            if (!IsCreator(participant))
                return new("No estás armando la campaña.");
            if (command is null || command.Action is not ("settings" or "create" or "release"))
                return new("La app de este jugador es de otra versión. Actualicen los dos a la misma.");
            handler = CreationHandler;
        }
        if (handler is null)
            return new("El anfitrión ya no está armando la campaña.");
        if (command.Action != "release")
        {
            if (command.Settings is not { } settings)
                return new("Faltan los datos de la campaña.");
            if (CheckCampaignTexts(settings) is { } refused)
                return new(refused);
        }
        return await handler(command, cancellationToken);
    }

    /// <summary>The checks on a campaign's texts written in someone else's app; null when they pass.</summary>
    public static string? CheckCampaignTexts(CampaignSettings settings)
    {
        if (settings.Name.Length > MaxCampaignName)
            return $"El nombre de la campaña puede tener hasta {MaxCampaignName} caracteres.";
        if (settings.Premise.Length > MaxPremise)
            return $"La premisa puede tener hasta {MaxPremise} caracteres.";
        if (settings.Preferences.Texts.Any(t => t.Length > CampaignPreferences.MaxText))
            return $"Cada preferencia puede tener hasta {CampaignPreferences.MaxText} caracteres.";
        foreach (var text in settings.Preferences.Texts.Prepend(settings.Premise).Prepend(settings.Name))
        {
            if (text.Contains("```", StringComparison.Ordinal))
                return "El texto tiene caracteres que no van.";
            if (text.Trim().Length > 0 && PlayerInputGuard.Check(text) is { Allowed: false } verdict)
                return verdict.Notice ?? PlayerInputGuard.OffTopicNotice;
        }
        return null;
    }
}
