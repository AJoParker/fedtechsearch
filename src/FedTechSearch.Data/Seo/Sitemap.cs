using System.Text;
using System.Xml;

namespace FedTechSearch.Data.Seo;

/// <summary>sitemap.xml and robots.txt for search engines. URLs are absolute, from App:PublicBaseUrl.</summary>
public static class Sitemap
{
    /// <summary>Public pages besides job pages. /alerts and /admin are private and left out.</summary>
    public static readonly IReadOnlyList<string> StaticPaths = ["/", "/stats"];

    public static string Xml(string baseUrl, IEnumerable<string> activeJobIds)
    {
        var output = new StringBuilder();
        // No lastmod: we don't track when a posting's content changed, and a wrong date is worse than none.
        using (var xml = XmlWriter.Create(output, new XmlWriterSettings { Indent = true, Encoding = Encoding.UTF8 }))
        {
            xml.WriteStartDocument();
            xml.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");
            foreach (var path in StaticPaths) Url(xml, baseUrl + path);
            foreach (var id in activeJobIds) Url(xml, $"{baseUrl}/jobs/{Uri.EscapeDataString(id)}");
            xml.WriteEndElement();
        }
        // StringBuilder output is UTF-16; the response is UTF-8, so say so.
        return output.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"");
    }

    public static string RobotsTxt(string baseUrl) => $"""
        User-agent: *
        Allow: /
        Disallow: /alerts
        Disallow: /admin
        Disallow: /api/

        Sitemap: {baseUrl}/sitemap.xml

        """;

    private static void Url(XmlWriter xml, string loc)
    {
        xml.WriteStartElement("url");
        xml.WriteElementString("loc", loc);
        xml.WriteEndElement();
    }
}
