using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using FedTechSearch.Core.Model;
using FedTechSearch.Core.Seo;
using FedTechSearch.Data.Alerts;
using Microsoft.Extensions.Options;

namespace FedTechSearch.Data.Seo;

/// <summary>
/// Server-rendered /jobs/{id}: the Angular shell with the job's title, meta tags, canonical URL,
/// JSON-LD (active jobs only) and readable job text inside &lt;app-root&gt;. Angular replaces
/// that content when it boots, so visitors get the normal app and crawlers get real HTML.
/// Every value from the posting is HTML-encoded.
/// </summary>
public sealed partial class JobPageRenderer(IOptions<AppOptions> appOptions)
{
    private const int DescriptionLength = 155;
    private static readonly CultureInfo Us = CultureInfo.GetCultureInfo("en-US");

    // Escapes <, > and & inside the JSON so posting text can never close the script tag.
    private static readonly JsonSerializerOptions JsonLdOptions = new() { Encoder = JavaScriptEncoder.Default };

    public string BaseUrl => appOptions.Value.PublicBaseUrl.TrimEnd('/');

    public string CanonicalUrl(string jobId) => $"{BaseUrl}/jobs/{Uri.EscapeDataString(jobId)}";

    public string Render(string shell, Job job, IReadOnlyList<JobLocation> locations)
    {
        var canonical = CanonicalUrl(job.Id);
        var title = $"{job.WorkingTitle} – {job.Agency} · FedTech Search";
        var description = Excerpt(string.IsNullOrWhiteSpace(job.Summary) ? job.OfficialTitle : job.Summary);

        var head = new StringBuilder();
        head.Append($"""<meta name="description" content="{Attr(description)}">""").Append('\n');
        head.Append($"""<link rel="canonical" href="{Attr(canonical)}">""").Append('\n');
        head.Append($"""<meta property="og:type" content="website">""").Append('\n');
        head.Append($"""<meta property="og:site_name" content="FedTech Search">""").Append('\n');
        head.Append($"""<meta property="og:title" content="{Attr($"{job.WorkingTitle} – {job.Agency}")}">""").Append('\n');
        head.Append($"""<meta property="og:description" content="{Attr(description)}">""").Append('\n');
        head.Append($"""<meta property="og:url" content="{Attr(canonical)}">""").Append('\n');
        head.Append("""<meta name="twitter:card" content="summary">""").Append('\n');
        if (job.IsActive)
        {
            var jsonLd = JobPostingSchema.Build(job, locations, canonical).ToJsonString(JsonLdOptions);
            head.Append("""<script type="application/ld+json">""").Append(jsonLd).Append("</script>\n");
        }
        else
        {
            // Closed postings stay readable but leave Google's index (the response is also 410).
            head.Append("""<meta name="robots" content="noindex">""").Append('\n');
        }

        return Fill(shell, title, head.ToString(), Body(job));
    }

    public string RenderNotFound(string shell) => Fill(shell, "Job not found · FedTech Search",
        """<meta name="robots" content="noindex">""" + "\n",
        """
        <main class="job-page">
          <p><a href="/">← Back to search</a></p>
          <div class="empty">This job isn't in FedTech Search. It may have been removed from USAJOBS.</div>
        </main>
        """);

    /// <summary>Puts the title, head tags and body content into the shell.</summary>
    public static string Fill(string shell, string title, string headTags, string body)
    {
        var html = TitleTag().Replace(shell, _ => $"<title>{Html.Encode(title)}</title>", 1);
        html = DescriptionTag().Replace(html, "", 1);
        var headEnd = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        if (headEnd >= 0) html = html.Insert(headEnd, headTags);
        return AppRoot().Replace(html, m => $"{m.Groups[1].Value}{body}</app-root>", 1);
    }

    private static string Body(Job job)
    {
        var html = new StringBuilder();
        html.Append("""<main class="job-page"><p><a href="/">← Back to search</a></p>""");
        if (!job.IsActive)
            html.Append("""<div class="hidden-banner" role="status">This job is closed. It no longer accepts applications.</div>""");

        html.Append("""<article class="card open"><div class="card-main"><div class="card-top"><div>""");
        html.Append("<h2>").Append(Text(job.WorkingTitle)).Append("</h2>");
        html.Append("""<p class="official">""").Append(Text(job.OfficialTitle)).Append("</p></div>");
        html.Append("""<div class="pay">""");
        if (Salary(job) is { } salary) html.Append("<strong>").Append(Text(salary)).Append("</strong>");
        if (Grade(job) is { } grade) html.Append("<span>").Append(Text(grade)).Append("</span>");
        html.Append("</div></div>");

        html.Append("""<p class="meta">""");
        html.Append("<span>").Append(Text(job.Agency)).Append("</span>");
        html.Append("<span>").Append(Text(job.LocationDisplay)).Append("</span>");
        if (job.CloseDate is { } close) html.Append("<span>Closes ").Append(close.ToString("MMM d, yyyy", Us)).Append("</span>");
        html.Append("</p>");

        html.Append("""<div class="badges">""");
        foreach (var badge in new[] { job.RoleFamily, job.WorkArrangement, job.Clearance == "None" ? "" : job.Clearance })
            if (!string.IsNullOrWhiteSpace(badge)) html.Append("""<span class="badge">""").Append(Text(badge)).Append("</span>");
        html.Append("</div>");
        if (job.Tech.Count > 0)
        {
            html.Append("""<div class="chips">""");
            foreach (var tech in job.Tech) html.Append("""<span class="chip">""").Append(Text(tech)).Append("</span>");
            html.Append("</div>");
        }
        html.Append("</div>");

        if (job.IsActive && UsajobsLink(job.Url) is { } link)
            html.Append($"""<div class="card-actions"><a class="apply" href="{Attr(link)}" rel="noopener">Apply on USAJOBS ↗</a></div>""");

        html.Append("""<div class="detail">""");
        html.Append(JobPostingSchema.DescriptionHtml(job, remote: false));
        html.Append("</div></article></main>");
        return html.ToString();
    }

    /// <summary>Only real USAJOBS pages, normalized to https without a port (as in the web app's usajobsLink).</summary>
    public static string? UsajobsLink(string? raw)
    {
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)) return null;
        if (uri.Host != "usajobs.gov" && !uri.Host.EndsWith(".usajobs.gov", StringComparison.Ordinal)) return null;
        return new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri.ToString();
    }

    private static string? Salary(Job job) => job switch
    {
        { SalaryMin: { } min, SalaryMax: { } max } => $"{min.ToString("C0", Us)}–{max.ToString("C0", Us)}",
        { SalaryMin: { } min } => min.ToString("C0", Us),
        _ => null
    };

    private static string? Grade(Job job)
    {
        if (job.LowGrade is not { } low) return null;
        var range = job.HighGrade is { } high && high != low ? $"{low}–{high}" : $"{low}";
        return $"{job.PayPlan}-{range}";
    }

    private static string Excerpt(string text)
    {
        var flat = Whitespace().Replace(text, " ").Trim();
        if (flat.Length <= DescriptionLength) return flat;
        var cut = flat.LastIndexOf(' ', DescriptionLength - 1);
        return flat[..(cut > 80 ? cut : DescriptionLength - 1)].TrimEnd(',', ';', ':', '.') + "…";
    }

    private static string Text(string value) => Html.Encode(value);

    private static string Attr(string value) => Html.Encode(value);

    [GeneratedRegex(@"<title>.*?</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TitleTag();

    [GeneratedRegex("""<meta\s+name="description"[^>]*>\s*""", RegexOptions.IgnoreCase)]
    private static partial Regex DescriptionTag();

    [GeneratedRegex(@"(<app-root[^>]*>).*?</app-root>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex AppRoot();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
