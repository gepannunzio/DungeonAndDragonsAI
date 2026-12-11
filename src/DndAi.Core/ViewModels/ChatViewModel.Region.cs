using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Story;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The party's region map at a campaign Claude runs: the DM draws it with an image of kind "region" and pins the journal's
/// places on it (<c>"map": [x, y]</c>); a new picture starts a new map. Rebuilt by replaying the conversation.
/// </summary>
public sealed partial class ChatViewModel
{
    public RegionMapViewModel Region { get; } = new();

    /// <summary>The journal's places in the reply being read: their pins go on the map after the reply's picture.</summary>
    private readonly List<JournalEntry> _replyPlaces = [];

    /// <summary>The region picture on the map now (a newer one replaces it).</summary>
    private ChatImageViewModel? _regionImage;

    /// <summary>A reply's region picture, if any, then its places' pins.</summary>
    private void TakeRegion(IReadOnlyList<ChatImageViewModel> images, bool live)
    {
        var map = Region.Map;
        if (images.LastOrDefault(i => i.Request.Kind == ImageKind.Region) is { } picture)
        {
            _regionImage = picture;
            map = map.WithPicture(System.IO.Path.GetFileName(picture.Path), picture.Request.Title ?? "");
            if (!picture.HasImage)
            {
                picture.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(ChatImageViewModel.ImagePath) && ReferenceEquals(_regionImage, picture) && picture.HasImage)
                    {
                        Region.Refresh();
                        PublishToLobby();
                    }
                };
            }
        }
        map = map.WithPins(_replyPlaces);
        _replyPlaces.Clear();
        Region.Show(map, quietly: !live);
        Region.SetUnplaced(Journal.Entries);
    }

    /// <summary>The map the players at the table get: once its picture is on this PC, with every place (all are the party's).</summary>
    internal LobbyRegion? RegionForPlayers() => Region.HasPicture ? Region.Map.ForPlayers() : null;
}
