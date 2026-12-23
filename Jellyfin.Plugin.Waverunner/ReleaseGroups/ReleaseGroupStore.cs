using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Waverunner.ReleaseGroups;

/// <summary>
/// One album as a group remembers it.
/// </summary>
public sealed class StoredAlbum
{
    /// <summary>
    /// Gets or sets the album's id on this server. Jellyfin makes it from
    /// the album's folder, so it changes when the folder is moved or renamed.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the album's MusicBrainz release id, when its tags carry
    /// one: what finds the album again after its id changed.
    /// </summary>
    public string? MusicBrainzAlbumId { get; set; }

    /// <summary>
    /// Gets or sets the album's name when it was linked, for a person
    /// reading the file. Nothing is decided by it.
    /// </summary>
    public string? Name { get; set; }
}

/// <summary>
/// Albums that are releases of one album.
/// </summary>
public sealed class StoredGroup
{
    /// <summary>
    /// Gets or sets the group's own id.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets when the group was first made.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the albums in the group.
    /// </summary>
    public List<StoredAlbum> Albums { get; set; } = [];
}

/// <summary>
/// The release groups of this server, kept in one file under the server's
/// data folder (not the plugin's own folder, which an update replaces).
/// An album is in one group at most, and a group has two albums at least.
/// </summary>
public sealed class ReleaseGroupStore
{
    private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly ILogger<ReleaseGroupStore> _logger;
    private List<StoredGroup>? _groups;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReleaseGroupStore"/> class.
    /// </summary>
    /// <param name="paths">Where the server keeps its data.</param>
    /// <param name="logger">The logger.</param>
    public ReleaseGroupStore(IApplicationPaths paths, ILogger<ReleaseGroupStore> logger)
    {
        _path = Path.Combine(paths.DataPath, "waverunner", "release-groups.json");
        _logger = logger;
    }

    /// <summary>
    /// Every group, as a copy the caller may keep.
    /// </summary>
    /// <returns>The groups, oldest first.</returns>
    public IReadOnlyList<StoredGroup> All()
    {
        lock (_gate)
        {
            return Load().Select(Copy).ToList();
        }
    }

    /// <summary>
    /// Puts albums in one group. Groups any of them were already in are
    /// folded into it, so the result holds all of those albums too.
    /// </summary>
    /// <param name="albums">The albums to link.</param>
    /// <returns>The group they are in now.</returns>
    public StoredGroup Link(IReadOnlyList<StoredAlbum> albums)
    {
        lock (_gate)
        {
            var groups = Load();
            var ids = albums.Select(a => a.ItemId).ToHashSet();
            var touched = groups.Where(g => g.Albums.Any(a => ids.Contains(a.ItemId))).ToList();
            // The oldest group they touch keeps its id; the others fold into it.
            var into = touched.FirstOrDefault();
            if (into is null)
            {
                into = new StoredGroup { Id = Guid.NewGuid(), CreatedUtc = DateTime.UtcNow };
                groups.Add(into);
            }

            foreach (var other in touched.Skip(1))
            {
                into.Albums.AddRange(other.Albums);
                groups.Remove(other);
            }

            foreach (var album in albums)
            {
                var have = into.Albums.FirstOrDefault(a => a.ItemId == album.ItemId);
                if (have is null)
                {
                    into.Albums.Add(album);
                }
                else
                {
                    have.MusicBrainzAlbumId = album.MusicBrainzAlbumId;
                    have.Name = album.Name;
                }
            }

            Save(groups);
            return Copy(into);
        }
    }

    /// <summary>
    /// Ends a group: its albums stand alone again.
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <returns>False when there is no such group.</returns>
    public bool Dissolve(Guid groupId)
    {
        lock (_gate)
        {
            var groups = Load();
            if (groups.RemoveAll(g => g.Id == groupId) == 0)
            {
                return false;
            }

            Save(groups);
            return true;
        }
    }

    /// <summary>
    /// Takes one album out of a group. A group left with a single album
    /// ends with it.
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <param name="itemId">The album.</param>
    /// <returns>False when the group doesn't hold that album.</returns>
    public bool Remove(Guid groupId, Guid itemId)
    {
        lock (_gate)
        {
            var groups = Load();
            var group = groups.FirstOrDefault(g => g.Id == groupId);
            if (group is null || group.Albums.RemoveAll(a => a.ItemId == itemId) == 0)
            {
                return false;
            }

            if (group.Albums.Count < 2)
            {
                groups.Remove(group);
            }

            Save(groups);
            return true;
        }
    }

    /// <summary>
    /// Records that an album is known under a new id (its folder moved).
    /// </summary>
    /// <param name="groupId">The group.</param>
    /// <param name="was">The id the group holds.</param>
    /// <param name="now">The album's id today.</param>
    public void Repoint(Guid groupId, Guid was, Guid now)
    {
        lock (_gate)
        {
            var groups = Load();
            var album = groups.FirstOrDefault(g => g.Id == groupId)?.Albums.FirstOrDefault(a => a.ItemId == was);
            // Never two groups for one album: leave it if the new id is taken.
            if (album is null || groups.Any(g => g.Albums.Any(a => a.ItemId == now)))
            {
                return;
            }

            album.ItemId = now;
            Save(groups);
        }
    }

    private static StoredGroup Copy(StoredGroup g) => new()
    {
        Id = g.Id,
        CreatedUtc = g.CreatedUtc,
        Albums = g.Albums
            .Select(a => new StoredAlbum { ItemId = a.ItemId, MusicBrainzAlbumId = a.MusicBrainzAlbumId, Name = a.Name })
            .ToList(),
    };

    private List<StoredGroup> Load()
    {
        if (_groups is not null)
        {
            return _groups;
        }

        if (!File.Exists(_path))
        {
            return _groups = [];
        }

        // A file that can't be read is a reason to stop, not to start over:
        // starting over would save an empty list on top of it.
        using var stream = File.OpenRead(_path);
        var file = JsonSerializer.Deserialize<StoredFile>(stream)
            ?? throw new InvalidDataException($"{_path} is empty.");
        return _groups = file.Groups;
    }

    private void Save(List<StoredGroup> groups)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // Whole file to a neighbour first, then swapped in, so a crash
        // mid-write leaves the old file and never half of a new one.
        var next = _path + ".new";
        File.WriteAllText(next, JsonSerializer.Serialize(new StoredFile { Groups = groups }, _json));
        File.Move(next, _path, overwrite: true);
        _logger.LogDebug("Saved {Count} release groups", groups.Count);
    }

    private sealed class StoredFile
    {
        public int Format { get; set; } = 1;

        public List<StoredGroup> Groups { get; set; } = [];
    }
}
