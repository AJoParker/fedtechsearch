using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using FedTechSearch.Core.Seo;
using FedTechSearch.Data.Email;
using FedTechSearch.Data.Seo;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FedTechSearch.Data.Tests;

[Collection(PostgresCollection.Name)]
public sealed class JobPageTests(PostgresFixture db)
{
    private static readonly Regex JsonLd = new(@"<script type=""application/ld\+json"">(.*?)</script>", RegexOptions.Singleline);

    private WebApplicationFactory<Program> Api()
    {
        Environment.SetEnvironmentVariable("ConnectionStrings__Jobs", db.ConnectionString);
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseSetting("App:PublicBaseUrl", "https://fedtech.example")
            .UseSetting("Seo:ShellUrl", "")
            .ConfigureServices(s => s.AddSingleton<IEmailSender>(db.Emails)));
    }

    private async Task<Core.Model.Job> AnActiveJob()
    {
        using var scope = db.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Jobs.AsNoTracking()
            .Where(j => j.IsActive && j.Duties.Count > 0).OrderBy(j => j.Id).FirstAsync();
    }

    private async Task SetActive(string id, bool active)
    {
        using var scope = db.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Jobs.Where(j => j.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.IsActive, active));
    }

    [Fact]
    public async Task Active_job_page_has_meta_tags_json_ld_and_the_job_text()
    {
        var job = await AnActiveJob();
        using var api = Api();
        var response = await api.CreateClient().GetAsync($"/jobs/{job.Id}");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"<title>{Html.Encode(job.WorkingTitle)} – {Html.Encode(job.Agency)} · FedTech Search</title>", html);
        Assert.Contains($"""<link rel="canonical" href="https://fedtech.example/jobs/{job.Id}">""", html);
        Assert.Contains("""<meta property="og:title" """, html);
        Assert.DoesNotContain("noindex", html);

        var block = Assert.Single(JsonLd.Matches(html));
        using var schema = JsonDocument.Parse(block.Groups[1].Value);
        Assert.Equal("JobPosting", schema.RootElement.GetProperty("@type").GetString());
        Assert.Equal(job.OfficialTitle, schema.RootElement.GetProperty("title").GetString());

        var appRoot = html[html.IndexOf("<app-root>", StringComparison.Ordinal)..html.IndexOf("</app-root>", StringComparison.Ordinal)];
        Assert.Contains(Html.Encode(job.Duties[0].Trim()), appRoot);
        Assert.Contains("Apply on USAJOBS", appRoot);
    }

    [Fact]
    public async Task Closed_job_is_410_without_json_ld_and_unknown_job_is_404()
    {
        var job = await AnActiveJob();
        await SetActive(job.Id, false);
        try
        {
            using var api = Api();
            var client = api.CreateClient();
            var closed = await client.GetAsync($"/jobs/{job.Id}");
            var html = await closed.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.Gone, closed.StatusCode);
            Assert.Contains("""<meta name="robots" content="noindex">""", html);
            Assert.DoesNotContain("application/ld+json", html);
            Assert.Contains("This job is closed", html);
            Assert.DoesNotContain("Apply on USAJOBS", html);

            var missing = await client.GetAsync("/jobs/no-such-job");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Contains("noindex", await missing.Content.ReadAsStringAsync());
        }
        finally
        {
            await SetActive(job.Id, true);
        }
    }

    [Fact]
    public void The_angular_shell_keeps_its_scripts_and_gets_the_page_filled_in()
    {
        const string shell = """
            <!doctype html><html><head><title>FedTech Search</title>
            <meta name="description" content="generic"><link rel="stylesheet" href="styles.css"></head>
            <body><app-root></app-root><script src="main.js" type="module"></script></body></html>
            """;
        var html = JobPageRenderer.Fill(shell, "A & B", """<link rel="canonical" href="x">""", "<main>job</main>");

        Assert.Contains("<title>A &amp; B</title>", html);
        Assert.DoesNotContain("generic", html);
        Assert.Contains("""<link rel="canonical" href="x"></head>""", html);
        Assert.Contains("<app-root><main>job</main></app-root>", html);
        Assert.Contains("""<script src="main.js" type="module"></script>""", html);
        Assert.Contains("styles.css", html);
    }

    [Fact]
    public async Task Sitemap_lists_only_active_jobs_and_robots_points_to_it()
    {
        var closedJob = await AnActiveJob();
        await SetActive(closedJob.Id, false);
        try
        {
            using var api = Api();
            var client = api.CreateClient();
            var sitemap = XDocument.Parse(await client.GetStringAsync("/sitemap.xml"));
            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            var urls = sitemap.Descendants(ns + "loc").Select(l => l.Value).ToList();

            int activeCount;
            using (var scope = db.Services.CreateScope())
                activeCount = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Jobs.CountAsync(j => j.IsActive);

            Assert.Contains("https://fedtech.example/stats", urls);
            Assert.Contains("https://fedtech.example/", urls);
            Assert.Equal(activeCount, urls.Count(u => u.Contains("/jobs/")));
            Assert.DoesNotContain($"https://fedtech.example/jobs/{closedJob.Id}", urls);

            var robots = await client.GetStringAsync("/robots.txt");
            Assert.Contains("Sitemap: https://fedtech.example/sitemap.xml", robots);
            Assert.Contains("Disallow: /alerts", robots);
        }
        finally
        {
            await SetActive(closedJob.Id, true);
        }
    }
}
