using Jellyfin.Plugin.Buecher.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Buecher;

/// <summary>Einstiegspunkt des Plugins.</summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    public static Plugin? Instance { get; private set; }

    public static PluginConfiguration Options => Instance?.Configuration ?? new PluginConfiguration();

    public override string Name => "Deutsche Bücher";

    public override string Description => "Buchreihen erkennen und Metadaten von der Deutschen Nationalbibliothek und Open Library laden.";

    public override Guid Id => Guid.Parse("3f0c7c52-6a0e-4b0f-9a53-5d1f2b8e7a14");

    public IEnumerable<PluginPageInfo> GetPages() =>
    [
        new PluginPageInfo
        {
            Name = "DeutscheBuecher",
            EmbeddedResourcePath = "Jellyfin.Plugin.Buecher.Configuration.configPage.html"
        }
    ];
}
