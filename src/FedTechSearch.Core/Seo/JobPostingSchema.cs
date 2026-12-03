using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using FedTechSearch.Core.Enrichment;
using FedTechSearch.Core.Model;

namespace FedTechSearch.Core.Seo;

/// <summary>
/// schema.org JobPosting for Google's job search, built only from what the posting says. Only
/// active jobs get this markup; callers leave it off closed jobs. Google's rules (checked
/// 2026-11): a fully remote job needs jobLocationType TELECOMMUTE, at least one country in
/// applicantLocationRequirements, and a description that says it is 100% remote.
/// </summary>
public static class JobPostingSchema
{
    public const string RemoteSentence = "This position is 100% remote.";

    public static JsonObject Build(Job job, IReadOnlyList<JobLocation> locations, string canonicalUrl)
    {
        var remote = job.WorkArrangement == WorkArrangement.Remote;
        var posting = new JsonObject
        {
            ["@context"] = "https://schema.org/",
            ["@type"] = "JobPosting",
            ["title"] = job.OfficialTitle,
            ["description"] = DescriptionHtml(job, remote),
            ["datePosted"] = Date(job.OpenDate ?? job.FirstSeen),
            ["hiringOrganization"] = new JsonObject { ["@type"] = "Organization", ["name"] = job.Agency },
            ["identifier"] = new JsonObject { ["@type"] = "PropertyValue", ["name"] = job.Agency, ["value"] = job.AnnouncementNumber },
            ["directApply"] = false,
            ["url"] = canonicalUrl,
        };
        if (job.CloseDate is { } close) posting["validThrough"] = Date(close);

        if (remote)
        {
            posting["jobLocationType"] = "TELECOMMUTE";
            posting["applicantLocationRequirements"] = new JsonObject { ["@type"] = "Country", ["name"] = "USA" };
        }
        if (Places(job, locations) is { Count: > 0 } places) posting["jobLocation"] = places;

        if (BaseSalary(job) is { } salary) posting["baseSalary"] = salary;
        if (EmploymentTypes(job) is { Count: > 0 } types) posting["employmentType"] = types;
        return posting;
    }

    /// <summary>Summary, duties and qualifications, HTML-encoded and otherwise verbatim.</summary>
    public static string DescriptionHtml(Job job, bool remote)
    {
        var html = new StringBuilder();
        if (remote) html.Append("<p>").Append(RemoteSentence).Append("</p>");
        if (!string.IsNullOrWhiteSpace(job.Summary)) html.Append("<p>").Append(Encode(job.Summary)).Append("</p>");
        if (job.Duties.Count > 0)
        {
            html.Append("<h3>Duties</h3><ul>");
            foreach (var duty in job.Duties) html.Append("<li>").Append(Encode(duty)).Append("</li>");
            html.Append("</ul>");
        }
        if (!string.IsNullOrWhiteSpace(job.Qualifications))
            html.Append("<h3>Qualifications</h3><p>").Append(Encode(job.Qualifications)).Append("</p>");
        return html.ToString();
    }

    private static JsonArray Places(Job job, IReadOnlyList<JobLocation> locations)
    {
        var withCity = locations.Where(l => !string.IsNullOrWhiteSpace(l.City))
            .DistinctBy(l => (l.City, l.State)).ToList();
        var addresses = withCity.Count > 0
            ? withCity.Select(l => Address(l.City, l.State))
            : job.States.Distinct().Select(s => Address(null, s));
        return new JsonArray(addresses.Select(a => (JsonNode)new JsonObject { ["@type"] = "Place", ["address"] = a }).ToArray());
    }

    private static JsonObject Address(string? city, string? state)
    {
        var address = new JsonObject { ["@type"] = "PostalAddress" };
        if (!string.IsNullOrWhiteSpace(city)) address["addressLocality"] = city;
        if (!string.IsNullOrWhiteSpace(state)) address["addressRegion"] = state;
        address["addressCountry"] = "US";
        return address;
    }

    private static JsonObject? BaseSalary(Job job)
    {
        // USAJOBS RateIntervalCode: PA = per year, PH = per hour (others are rare and left out).
        var unit = job.SalaryInterval?.ToUpperInvariant() switch
        {
            "PA" or "PER YEAR" => "YEAR",
            "PH" or "PER HOUR" => "HOUR",
            _ => null
        };
        if (unit is null || (job.SalaryMin is null && job.SalaryMax is null)) return null;

        var value = new JsonObject { ["@type"] = "QuantitativeValue", ["unitText"] = unit };
        if (job.SalaryMin is { } min) value["minValue"] = min;
        if (job.SalaryMax is { } max) value["maxValue"] = max;
        return new JsonObject { ["@type"] = "MonetaryAmount", ["currency"] = "USD", ["value"] = value };
    }

    private static JsonArray EmploymentTypes(Job job)
    {
        var types = new List<string>();
        if (job.ScheduleType == ScheduleType.FullTime) types.Add("FULL_TIME");
        if (job.ScheduleType == ScheduleType.PartTime) types.Add("PART_TIME");
        if (job.AppointmentType == AppointmentType.Temporary) types.Add("TEMPORARY");
        if (job.AppointmentType == AppointmentType.Internship) types.Add("INTERN");
        return new JsonArray(types.Select(t => (JsonNode)t).ToArray());
    }

    private static string Date(DateTime value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Encode(string text) => Html.Encode(text.Trim());
}
