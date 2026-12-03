using System.Text;

namespace FedTechSearch.Core.Seo;

public static class Html
{
    /// <summary>
    /// Escapes the five characters that matter in HTML text and attributes. Unlike
    /// WebUtility.HtmlEncode, it leaves characters such as "·" and "é" readable instead of
    /// turning them into numeric entities.
    /// </summary>
    public static string Encode(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var output = new StringBuilder(text.Length + 16);
        foreach (var c in text)
        {
            output.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&#39;",
                _ => c.ToString()
            });
        }
        return output.ToString();
    }
}
