using Jellyfin.Plugin.Buecher.Dnb;
using Jellyfin.Plugin.Buecher.OpenLibrary;
using Jellyfin.Plugin.Buecher.Reading;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Buecher;

/// <summary>Meldet die Dienste des Plugins beim Server an.</summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<DnbClient>();
        serviceCollection.AddSingleton<OpenLibraryClient>();
        serviceCollection.AddSingleton<ProgressStore>();
        serviceCollection.AddSingleton<ViewStore>();
        serviceCollection.AddSingleton<CommentStore>();
        serviceCollection.AddSingleton<Neighbours>();
        serviceCollection.AddSingleton<BookmarkStore>();
        serviceCollection.AddSingleton<StatisticStore>();
        serviceCollection.AddSingleton<BookFiles>();
        serviceCollection.AddSingleton<ReadingPosition>();
        serviceCollection.AddSingleton<IStartupFilter, WebClientFilter>();
    }
}
