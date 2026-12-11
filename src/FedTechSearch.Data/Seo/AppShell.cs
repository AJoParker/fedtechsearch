using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FedTechSearch.Data.Seo;

public sealed class SeoOptions
{
    public const string Section = "Seo";

    /// <summary>
    /// Where the built Angular index.html can be fetched (compose: http://web/index.html). Empty
    /// means the built-in shell: correct for crawlers, but without the interactive app.
    /// </summary>
    public string? ShellUrl { get; set; }
}

/// <summary>
/// The Angular app's index.html, which server-rendered pages are poured into so the app still
/// boots on top of them. Cached for a minute; falls back to a minimal shell when the web
/// container can't be reached.
/// </summary>
public sealed class AppShell(IHttpClientFactory http, IOptions<SeoOptions> options, TimeProvider time, ILogger<AppShell> logger)
{
    public const string HttpClientName = "app-shell";
    // Short: index.html names hashed bundles (main-XXXX.js), and after a web deploy the old ones are
    // gone, so a stale shell would load a missing script until it expires.
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryFallbackAfter = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private string? _html;
    private DateTimeOffset _expires;

    public const string Fallback = """
        <!doctype html>
        <html lang="en">
        <head>
          <meta charset="utf-8">
          <title>FedTech Search</title>
          <meta name="description" content="Search federal tech jobs by role, tech stack, seniority, clearance and work arrangement.">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <link rel="icon" type="image/svg+xml" href="/favicon.svg">
        </head>
        <body>
          <header class="top"><a class="brand" href="/"><h1>FedTech Search</h1></a></header>
          <app-root></app-root>
          <footer class="foot">
            <p>Job announcements come from the public USAJOBS API. FedTech Search is an independent site, not affiliated with USAJOBS, OPM or any federal agency.</p>
            <a href="/privacy">Privacy</a>
          </footer>
        </body>
        </html>
        """;

    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        if (_html is { } cached && time.GetUtcNow() < _expires) return cached;
        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_html is { } fresh && time.GetUtcNow() < _expires) return fresh;
            var (html, lifetime) = await FetchAsync(cancellationToken);
            _html = html;
            _expires = time.GetUtcNow() + lifetime;
            return html;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<(string Html, TimeSpan Lifetime)> FetchAsync(CancellationToken cancellationToken)
    {
        var url = options.Value.ShellUrl;
        if (string.IsNullOrWhiteSpace(url)) return (Fallback, CacheFor);
        try
        {
            var html = await http.CreateClient(HttpClientName).GetStringAsync(url, cancellationToken);
            if (html.Contains("<app-root", StringComparison.OrdinalIgnoreCase)) return (html, CacheFor);
            logger.LogWarning("App shell from {Url} has no <app-root>; using the built-in shell", url);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Could not fetch the app shell from {Url} ({Error}); using the built-in shell", url, ex.GetType().Name);
        }
        return (Fallback, RetryFallbackAfter);
    }
}
