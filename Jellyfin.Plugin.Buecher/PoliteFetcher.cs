using System.Net;
using MediaBrowser.Common.Net;

namespace Jellyfin.Plugin.Buecher;

/// <summary>Lädt Text aus dem Netz, höchstens eine Anfrage pro Sekunde, um freie Dienste zu schonen.</summary>
public sealed class PoliteFetcher : IDisposable
{
    private static readonly TimeSpan _pause = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _longest = TimeSpan.FromSeconds(30);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _last = DateTime.MinValue;

    public PoliteFetcher(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>Liefert den Inhalt oder null, wenn es die Seite nicht gibt.</summary>
    public async Task<string?> GetAsync(string url, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            for (var attempt = 0; ; attempt++)
            {
                var wait = _last + _pause - DateTime.UtcNow;
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, ct).ConfigureAwait(false);
                }

                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.UserAgent.ParseAdd("JellyfinBuecher/1.6 (+https://github.com/Caralinchen/Idk)");
                using var response = await _httpClientFactory.CreateClient(NamedClient.Default).SendAsync(request, ct).ConfigureAwait(false);
                _last = DateTime.UtcNow;
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                // Der Dienst bittet um eine Pause. So lange warten, wie er vorgibt, aber höchstens 30 Sekunden.
                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable && attempt < 2)
                {
                    var pause = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * (attempt + 1));
                    await Task.Delay(pause < _longest ? pause : _longest, ct).ConfigureAwait(false);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _last = DateTime.UtcNow;
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
