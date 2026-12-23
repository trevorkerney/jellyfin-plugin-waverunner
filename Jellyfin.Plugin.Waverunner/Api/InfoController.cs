using System;
using System.Collections.Generic;
using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Waverunner.Api;

/// <summary>
/// How waverunner finds out the plugin is installed and what it can do.
/// </summary>
[ApiController]
[Authorize]
[Route("Waverunner")]
[Produces(MediaTypeNames.Application.Json)]
public class InfoController : ControllerBase
{
    /// <summary>
    /// Says which plugin version is running and what it offers. A server
    /// without the plugin answers this address with "not found", which is
    /// how waverunner tells the two apart.
    /// </summary>
    /// <returns>The plugin's version and features.</returns>
    [HttpGet("Info")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<PluginInfo> GetInfo()
    {
        var version = Plugin.Instance?.Version ?? new Version(0, 0, 0, 0);
        // What the library is, as opposed to what one account thinks of it,
        // is an administrator's to change — as it is in Jellyfin itself.
        var canEdit = User.IsInRole("Administrator");
        return new PluginInfo(version.ToString(), Plugin.ApiVersion, Features.All, canEdit);
    }
}

/// <summary>
/// What the Info address answers.
/// </summary>
/// <param name="Version">The plugin's own version.</param>
/// <param name="ApiVersion">The version of the addresses it serves.</param>
/// <param name="Features">The names of what this plugin can do.</param>
/// <param name="CanEdit">Whether the account asking may change what the plugin holds about the library.</param>
public record PluginInfo(string Version, int ApiVersion, IReadOnlyList<string> Features, bool CanEdit);

/// <summary>
/// The names waverunner looks for before using a part of the plugin. A
/// feature gets its name here when it is built, so an older plugin simply
/// doesn't list it.
/// </summary>
public static class Features
{
    /// <summary>
    /// Albums linked as releases of one album (the ReleaseGroups addresses).
    /// </summary>
    public const string ReleaseGroups = "release-groups";

    /// <summary>
    /// Gets every feature this build offers.
    /// </summary>
    public static IReadOnlyList<string> All { get; } = [ReleaseGroups];
}
