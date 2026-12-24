using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Buecher.Reading;

/// <summary>
/// Meldet den Reader in der Jellyfin-Oberfläche als Abspieler für Bücher an.
/// Dafür werden index.html und config.json beim Ausliefern ergänzt, die Dateien auf der Platte bleiben unverändert.
/// </summary>
public class WebClientFilter : IStartupFilter
{
    public const string PlayerName = "buecherregalPlayer";

    private readonly ILogger<WebClientFilter> _logger;

    public WebClientFilter(ILogger<WebClientFilter> logger)
    {
        _logger = logger;
    }

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        => app =>
        {
            app.Use(HandleAsync);
            next(app);
        };

    public static string AddScript(string html)
    {
        var tag = $"<script src=\"../Buecher/Datei/jellyfin.js?v={typeof(WebClientFilter).Assembly.GetName().Version}\"></script>";
        var head = html.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
        return head < 0 || html.Contains(tag, StringComparison.Ordinal) ? html : html.Insert(head + 6, tag);
    }

    public static string AddPlayer(string json)
    {
        var root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        if (root?["plugins"] is JsonArray plugins && !plugins.Any(p => p?.GetValueKind() == JsonValueKind.String && p.GetValue<string>() == PlayerName))
        {
            plugins.Add((JsonNode)PlayerName);
            return root.ToJsonString();
        }

        return json;
    }

    private async Task HandleAsync(HttpContext context, RequestDelegate next)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        Func<string, string>? change = path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase) || path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)
            ? AddScript
            : path.EndsWith("/web/config.json", StringComparison.OrdinalIgnoreCase) ? AddPlayer : null;

        if (change is null || !HttpMethods.IsGet(context.Request.Method) || !Plugin.Options.ReplaceReader)
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // Unverpackt und vollständig anfordern, sonst ließe sich der Inhalt nicht ergänzen.
        foreach (var header in new[] { "Accept-Encoding", "If-None-Match", "If-Modified-Since", "Range" })
        {
            context.Request.Headers.Remove(header);
        }

        var original = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = original;
        }

        var data = buffer.ToArray();
        if (context.Response.StatusCode == StatusCodes.Status200OK && !context.Response.Headers.ContainsKey("Content-Encoding"))
        {
            try
            {
                var text = Encoding.UTF8.GetString(data);
                var changed = change(text);
                if (!ReferenceEquals(changed, text))
                {
                    data = Encoding.UTF8.GetBytes(changed);
                    context.Response.Headers.Remove("ETag");
                    context.Response.Headers.Remove("Last-Modified");
                    context.Response.Headers.CacheControl = "no-cache";
                    context.Response.ContentLength = data.Length;
                }
            }
            catch (JsonException ex)
            {
                // Dann bleibt der eingebaute Reader aktiv.
                _logger.LogWarning(ex, "Bücherregal: config.json der Weboberfläche ist nicht lesbar");
            }
        }

        if (data.Length > 0)
        {
            await original.WriteAsync(data, context.RequestAborted).ConfigureAwait(false);
        }
    }
}
