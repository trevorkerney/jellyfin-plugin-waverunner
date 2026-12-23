using System;
using Jellyfin.Plugin.Waverunner.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Waverunner;

/// <summary>
/// The waverunner plugin: holds on the server what waverunner knows about a
/// library and Jellyfin itself has no place for.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>
{
    /// <summary>
    /// The version of the addresses this plugin serves, as waverunner sees
    /// them. It goes up only when an existing address changes its meaning;
    /// new addresses are announced by name instead (see the Info address).
    /// </summary>
    public const int ApiVersion = 1;

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="applicationPaths">Instance of the <see cref="IApplicationPaths"/> interface.</param>
    /// <param name="xmlSerializer">Instance of the <see cref="IXmlSerializer"/> interface.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => "Waverunner";

    /// <inheritdoc />
    public override string Description => "Holds what waverunner knows about a library and Jellyfin has no place for.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("81a98fc7-22c1-4555-84d5-e8f48e17b7ec");

    /// <summary>
    /// Gets the running plugin.
    /// </summary>
    public static Plugin? Instance { get; private set; }
}
