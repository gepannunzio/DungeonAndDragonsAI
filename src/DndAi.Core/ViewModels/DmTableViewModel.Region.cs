using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using DndAi.Core.Dm;
using DndAi.Core.Images;
using DndAi.Core.Lobby;
using DndAi.Core.Story;

namespace DndAi.Core.ViewModels;

/// <summary>
/// The party's region map at a table a person runs: the DM picks the picture, pins the places (hidden until the party finds
/// them), and shows it to the players, who see only the places they know and the land around them. Kept in
/// <see cref="Campaign.Region"/>; a remote DM's changes go to the host's PC, which checks them.
/// </summary>
public sealed partial class DmTableViewModel
{
    public RegionMapViewModel Region { get; } = new(canEdit: true, seeThrough: true);

    private void SetUpRegion()
    {
        Region.FindPicture = _images.PathOf;
        if (!ReferenceEquals(_images, ImageStudio.None))
            Region.KeepPicture = KeepRegionPictureAsync;
        Region.Show(Campaign.Region ?? RegionMap.Empty, quietly: true);
        Region.Edited += OnRegionEdited;
    }

    /// <summary>The DM's picture for the map, kept with the table's pictures (a remote DM's goes up to the host's PC).</summary>
    private async Task<(string? File, string? Error)> KeepRegionPictureAsync(string path)
    {
        try
        {
            var bytes = ImageFiles.Read(path);
            if (_remote is { } remote)
                return await remote.UploadAsync(bytes, remote.Stopping) is { } key ? (key, null) : (null, "No pude subir la imagen.");
            return (System.IO.Path.GetFileName(_images.SaveUpload(bytes, "Mapa de la región").Path), null);
        }
        catch (ImageImportException ex)
        {
            return (null, ex.Message);
        }
        catch (Exception ex) when (ex is LobbyException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return (null, $"No pude subir la imagen: {ex.Message}");
        }
    }

    private void OnRegionEdited(RegionMap map)
    {
        Campaign.Region = map;
        if (_remote is { } remote)
        {
            remote.Queue(new LobbyDmCommand("region", JsonSerializer.Serialize(map, LobbyRpc.Json)));
            return;
        }
        Publish();
        _ = SaveAsync();
    }

    /// <summary>What the players get: nothing until the DM shows it and its picture is here; then only the places they know.</summary>
    private LobbyRegion? RegionForPlayers() =>
        Campaign.Region is { Shown: true } region && Region.HasPicture ? region.ForPlayers() : null;

    /// <summary>The remote DM's map, made safe here: a picture of this table's, guarded texts, places within the limits.</summary>
    private LobbyDmResult TakeRemoteRegion(string? json)
    {
        RegionMap? sent;
        try
        {
            sent = JsonSerializer.Deserialize<RegionMap>(json ?? "null", LobbyRpc.Json);
        }
        catch (JsonException)
        {
            sent = null;
        }
        if (sent is null)
            return new("El mapa de la región llegó mal.");
        var map = RegionMap.Clean(sent, picture => _images.PathOf(picture) is not null, text => PlayerInputGuard.Check(text).Allowed);
        Campaign.Region = map.Picture is null && map.Places.Count == 0 ? null : map;
        Region.Show(map, quietly: true);
        Publish();
        _ = SaveAsync();
        return new();
    }

    /// <summary>Claude's picture becomes the party's region map (the old map's places go with the old picture).</summary>
    [RelayCommand]
    private void UseImageAsRegion()
    {
        if (!IsImageAnswer)
            return;
        if (Image is not { HasImage: true } drawn)
        {
            AssistantStatus = "La imagen todavía no está: esperá a que termine de dibujarse.";
            return;
        }
        Region.UsePicture(System.IO.Path.GetFileName(drawn.Path), drawn.Caption);
        AssistantStatus = null;
        IsAssistantOpen = false;
        Region.OpenCommand.Execute(null);
    }

    /// <summary>The map's picture is on the host's PC: the remote DM's app brings it before showing it.</summary>
    private async Task BringRegionPictureAsync()
    {
        if (_remote is null || Campaign.Region?.Picture is not { } key || _images.PathOf(key) is not null)
            return;
        try
        {
            if (await _remote.FetchAsync(key, cancellationToken: _remote.Stopping) is not null)
                Region.Refresh();
        }
        catch (OperationCanceledException)
        {
        }
    }
}
