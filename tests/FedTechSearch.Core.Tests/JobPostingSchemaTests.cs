using System.Text.Json.Nodes;
using FedTechSearch.Core.Enrichment;
using FedTechSearch.Core.Model;
using FedTechSearch.Core.Seo;
using FedTechSearch.Data.Ingest;

namespace FedTechSearch.Core.Tests;

public sealed class JobPostingSchemaTests(FixtureData data) : IClassFixture<FixtureData>
{
    private const string Url = "https://example.test/jobs/1";

    /// <summary>A real fixture posting, mapped the way ingest stores it.</summary>
    private (Job Job, List<JobLocation> Locations) Posting(string workArrangement)
    {
        var raw = data.Jobs.Values.First(r => r.GeoLocations.Count > 0 && r.SalaryMin != null);
        var job = new Job { Id = raw.Id, FirstSeen = new DateTime(2026, 11, 1), WorkArrangement = workArrangement };
        IngestService.ApplyRaw(job, raw);
        var locations = raw.GeoLocations.Select(g => new JobLocation { City = g.City, State = g.State, Country = g.Country }).ToList();
        return (job, locations);
    }

    [Fact]
    public void On_site_job_lists_its_places_salary_and_identifier()
    {
        var (job, locations) = Posting(WorkArrangement.OnSite);
        var schema = JobPostingSchema.Build(job, locations, Url);

        Assert.Equal("JobPosting", (string?)schema["@type"]);
        Assert.Equal(job.OfficialTitle, (string?)schema["title"]);
        Assert.Equal(job.OpenDate!.Value.ToString("yyyy-MM-dd"), (string?)schema["datePosted"]);
        Assert.Equal(job.CloseDate!.Value.ToString("yyyy-MM-dd"), (string?)schema["validThrough"]);
        Assert.Equal(job.Agency, (string?)schema["hiringOrganization"]!["name"]);
        Assert.Equal(job.AnnouncementNumber, (string?)schema["identifier"]!["value"]);
        Assert.False((bool)schema["directApply"]!);
        Assert.Equal(Url, (string?)schema["url"]);

        Assert.Null(schema["jobLocationType"]);
        var place = schema["jobLocation"]!.AsArray()[0]!;
        Assert.Equal(locations[0].City, (string?)place["address"]!["addressLocality"]);
        Assert.Equal("US", (string?)place["address"]!["addressCountry"]);

        var salary = schema["baseSalary"]!;
        Assert.Equal("USD", (string?)salary["currency"]);
        Assert.Equal("YEAR", (string?)salary["value"]!["unitText"]);
        Assert.Equal(job.SalaryMin, (decimal?)salary["value"]!["minValue"]);
        Assert.Equal(job.SalaryMax, (decimal?)salary["value"]!["maxValue"]);
        Assert.Contains("FULL_TIME", schema["employmentType"]!.AsArray().Select(t => (string?)t));
    }

    [Fact]
    public void Fully_remote_job_is_telecommute_with_a_country_and_says_so()
    {
        var (job, locations) = Posting(WorkArrangement.Remote);
        var schema = JobPostingSchema.Build(job, locations, Url);

        Assert.Equal("TELECOMMUTE", (string?)schema["jobLocationType"]);
        Assert.Equal("Country", (string?)schema["applicantLocationRequirements"]!["@type"]);
        Assert.Equal("USA", (string?)schema["applicantLocationRequirements"]!["name"]);
        Assert.StartsWith($"<p>{JobPostingSchema.RemoteSentence}</p>", (string?)schema["description"]);
    }

    [Fact]
    public void Telework_eligible_is_not_remote()
    {
        var (job, locations) = Posting(WorkArrangement.Telework);
        var schema = JobPostingSchema.Build(job, locations, Url);

        Assert.Null(schema["jobLocationType"]);
        Assert.Null(schema["applicantLocationRequirements"]);
        Assert.NotEmpty(schema["jobLocation"]!.AsArray());
        Assert.DoesNotContain(JobPostingSchema.RemoteSentence, (string?)schema["description"]);
    }

    [Fact]
    public void Posting_text_is_html_encoded_and_unknown_pay_intervals_are_left_out()
    {
        var job = new Job
        {
            Id = "x",
            OfficialTitle = "IT Specialist",
            Agency = "Agency",
            FirstSeen = new DateTime(2026, 11, 2),
            Summary = "Use <script>alert(1)</script> & more",
            Duties = ["Build A < B"],
            SalaryMin = 30,
            SalaryMax = 40,
            SalaryInterval = "PD",
            States = ["Texas"]
        };
        var schema = JobPostingSchema.Build(job, [], Url);
        var description = (string)schema["description"]!;

        Assert.DoesNotContain("<script>", description);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt; &amp; more", description);
        Assert.Contains("<li>Build A &lt; B</li>", description);
        Assert.Equal("2026-11-02", (string?)schema["datePosted"]); // falls back to FirstSeen
        Assert.Null(schema["validThrough"]);
        Assert.Null(schema["baseSalary"]);
        Assert.Null(schema["employmentType"]);
        Assert.Equal("Texas", (string?)schema["jobLocation"]!.AsArray()[0]!["address"]!["addressRegion"]); // state fallback
    }
}
