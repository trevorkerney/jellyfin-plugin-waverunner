# jellyfin-plugin-waverunner

A Jellyfin server plugin for [waverunner](https://github.com/trevorkerney/waverunner).

waverunner can use a Jellyfin server as a library. Some of what it knows about a library has no place in Jellyfin itself. This plugin stores those things on the server and serves them beside Jellyfin's own API, so they follow the library to every device.

The plugin is optional. Without it, waverunner works with a Jellyfin server as far as Jellyfin's own API goes.

## Status

Early. One feature so far:

- **Release groups.** Jellyfin keeps every edition of an album (the original, a remaster, a deluxe edition) as a separate album. An administrator can link such albums as releases of one album. waverunner then shows them as one album with a release to pick; Jellyfin and other apps still show separate albums, and nothing in the files or in Jellyfin's own data changes.

## Requirements

- Jellyfin **12.4**. A plugin only loads in the server version it was built for; in any other, Jellyfin lists it as "NotSupported".
- The .NET 10 SDK, to build it.

## Build

```
dotnet build -c Release
```

The plugin is `Jellyfin.Plugin.Waverunner/bin/Release/net10.0/Jellyfin.Plugin.Waverunner.dll`.

## Install by hand

1. Stop Jellyfin.
2. Make a folder named `Waverunner` inside the server's `plugins` folder and copy the DLL into it.
3. Start Jellyfin. The plugin appears under Dashboard → Plugins as "Waverunner".

## What it serves

Every address is under `/Waverunner` on the Jellyfin server and needs a signed-in Jellyfin user.

| Address | Who | Answers |
| --- | --- | --- |
| `GET /Waverunner/Info` | any user | `{ "Version", "ApiVersion", "Features", "CanEdit" }`: the plugin's version, the version of its addresses, the names of what it can do (`release-groups`), and whether this user may change what the plugin holds (administrators only). A server without the plugin answers "not found". |
| `GET /Waverunner/ReleaseGroups` | any user | `{ "Groups": [{ "Id", "Albums": [{ "ItemId", "Name", "Missing" }] }] }`: every release group. `Missing` marks an album the server no longer has; the group still remembers it. |
| `POST /Waverunner/ReleaseGroups` | administrator | Body `{ "AlbumIds": [...] }`, two or more album ids. Links them as one group and answers with it. An album is in one group at most, so groups any of them were already in are folded into this one. |
| `DELETE /Waverunner/ReleaseGroups/{groupId}` | administrator | Ends the group; its albums stand alone again. |
| `DELETE /Waverunner/ReleaseGroups/{groupId}/Albums/{albumId}` | administrator | Takes one album out. A group left with fewer than two albums ends. |

## Where it keeps things

In one JSON file, `data/waverunner/release-groups.json`, under the server's data folder. It holds album ids, their MusicBrainz release ids and their names, and nothing about users. Removing the plugin leaves the file; deleting the file forgets every link.

Jellyfin derives an album's id from its path, so moving or renaming an album's folder gives it a new id. The plugin then finds the album again by its MusicBrainz release id, if exactly one album carries it. Otherwise the album is reported as `Missing` until it is linked again.

## Licence

GPL-3.0, as required of anything built against Jellyfin's server packages. See [LICENSE](LICENSE).
