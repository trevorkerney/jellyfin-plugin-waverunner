using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Net.Mime;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.Waverunner.ReleaseGroups;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Waverunner.Api;

/// <summary>
/// Release groups: albums on this server that are releases of one album
/// (an original and its deluxe edition, a mono and a stereo). Jellyfin
/// keeps each as its own album and goes on doing so; the group only says
/// they belong together. Anyone signed in may read them; an administrator
/// makes and ends them.
/// </summary>
[ApiController]
[Authorize]
[Route("Waverunner/ReleaseGroups")]
[Produces(MediaTypeNames.Application.Json)]
public class ReleaseGroupsController : ControllerBase
{
    /// <summary>
    /// The name Jellyfin files an album's MusicBrainz release id under.
    /// (Spelled out in full: a controller has a MetadataProvider of its own.)
    /// </summary>
    private const string MusicBrainzAlbum = nameof(MediaBrowser.Model.Entities.MetadataProvider.MusicBrainzAlbum);

    private readonly ReleaseGroupStore _store;
    private readonly ILibraryManager _library;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReleaseGroupsController"/> class.
    /// </summary>
    /// <param name="store">The release groups.</param>
    /// <param name="library">The server's library.</param>
    public ReleaseGroupsController(ReleaseGroupStore store, ILibraryManager library)
    {
        _store = store;
        _library = library;
    }

    /// <summary>
    /// Every release group on the server.
    /// </summary>
    /// <returns>The groups.</returns>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<ReleaseGroupList> GetAll()
    {
        return new ReleaseGroupList(_store.All().Select(Describe).ToList());
    }

    /// <summary>
    /// Links albums as releases of one album. Any group one of them is
    /// already in takes the others in, so linking A with B and then B with
    /// C leaves one group of three.
    /// </summary>
    /// <param name="request">The albums.</param>
    /// <returns>The group they are in now.</returns>
    [HttpPost]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<ReleaseGroup> Link([FromBody, Required] LinkAlbumsRequest request)
    {
        var ids = request.AlbumIds.Distinct().ToList();
        if (ids.Count < 2)
        {
            return BadRequest("A release group needs two albums or more.");
        }

        var albums = new List<StoredAlbum>(ids.Count);
        foreach (var id in ids)
        {
            if (_library.GetItemById(id) is not MusicAlbum album)
            {
                return NotFound($"{id:N} is not an album on this server.");
            }

            albums.Add(Remember(album));
        }

        return Describe(_store.Link(albums));
    }

    /// <summary>
    /// Ends a group: its albums stand alone again.
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <returns>Nothing.</returns>
    [HttpDelete("{groupId}")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult Dissolve([FromRoute, Required] Guid groupId)
    {
        return _store.Dissolve(groupId) ? NoContent() : NotFound();
    }

    /// <summary>
    /// Takes one album out of a group. A group left with a single album
    /// ends with it.
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <param name="albumId">The album.</param>
    /// <returns>Nothing.</returns>
    [HttpDelete("{groupId}/Albums/{albumId}")]
    [Authorize(Policy = Policies.RequiresElevation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult Remove([FromRoute, Required] Guid groupId, [FromRoute, Required] Guid albumId)
    {
        return _store.Remove(groupId, albumId) ? NoContent() : NotFound();
    }

    private static StoredAlbum Remember(MusicAlbum album) => new()
    {
        ItemId = album.Id,
        MusicBrainzAlbumId = album.GetProviderId(MusicBrainzAlbum),
        Name = album.Name,
    };

    /// <summary>
    /// A stored group as it is today: each album looked up, and one whose
    /// id no longer exists looked for by its MusicBrainz release id.
    /// </summary>
    private ReleaseGroup Describe(StoredGroup group)
    {
        var albums = new List<ReleaseGroupAlbum>(group.Albums.Count);
        foreach (var stored in group.Albums)
        {
            var album = _library.GetItemById(stored.ItemId) as MusicAlbum ?? FindAgain(group, stored);
            albums.Add(album is null
                ? new ReleaseGroupAlbum(stored.ItemId, stored.Name, true)
                : new ReleaseGroupAlbum(album.Id, album.Name, false));
        }

        return new ReleaseGroup(group.Id, albums);
    }

    /// <summary>
    /// An album whose id is gone (its folder was moved or renamed) is the
    /// same album if exactly one album on the server carries its MusicBrainz
    /// release id. Anything less sure stays missing: the group keeps the
    /// album on record and says so.
    /// </summary>
    private MusicAlbum? FindAgain(StoredGroup group, StoredAlbum stored)
    {
        if (string.IsNullOrEmpty(stored.MusicBrainzAlbumId))
        {
            return null;
        }

        var found = _library.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.MusicAlbum],
            HasAnyProviderId = new Dictionary<string, string> { [MusicBrainzAlbum] = stored.MusicBrainzAlbumId },
            Recursive = true,
        }).OfType<MusicAlbum>().ToList();
        if (found.Count != 1)
        {
            return null;
        }

        _store.Repoint(group.Id, stored.ItemId, found[0].Id);
        return found[0];
    }
}

/// <summary>
/// The albums to link.
/// </summary>
public class LinkAlbumsRequest
{
    /// <summary>
    /// Gets or sets the ids of the albums.
    /// </summary>
    [Required]
    public IReadOnlyList<Guid> AlbumIds { get; set; } = [];
}

/// <summary>
/// Every release group.
/// </summary>
/// <param name="Groups">The groups.</param>
public record ReleaseGroupList(IReadOnlyList<ReleaseGroup> Groups);

/// <summary>
/// Albums that are releases of one album.
/// </summary>
/// <param name="Id">The group's id.</param>
/// <param name="Albums">Its albums.</param>
public record ReleaseGroup(Guid Id, IReadOnlyList<ReleaseGroupAlbum> Albums);

/// <summary>
/// One album of a group.
/// </summary>
/// <param name="ItemId">The album's id on this server.</param>
/// <param name="Name">The album's name.</param>
/// <param name="Missing">The server has no such album right now. The group still remembers it.</param>
public record ReleaseGroupAlbum(Guid ItemId, string? Name, bool Missing);
