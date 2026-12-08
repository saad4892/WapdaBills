using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace WapdaBill.Services;

public static class PlainText
{
    private static readonly Regex LinkPattern = new(@"\[(.*?)\]\((.*?)\)", RegexOptions.Compiled);
    private static readonly Regex BoldPattern = new(@"\*\*(.+?)\*\*", RegexOptions.Compiled);

    public static string ToHtml(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "";
        }

        var blocks = value.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        var html = new StringBuilder();
        foreach (var block in blocks)
        {
            var lines = block.Split('\n').Select(line => line.TrimEnd()).Where(line => line.Length > 0).ToList();
            if (lines.Count == 0)
            {
                continue;
            }

            if (lines.All(line => line.StartsWith("- ", StringComparison.Ordinal)))
            {
                html.Append("<ul>");
                foreach (var line in lines)
                {
                    html.Append("<li>").Append(FormatInline(WebUtility.HtmlEncode(line[2..].Trim()))).Append("</li>");
                }

                html.Append("</ul>");
                continue;
            }

            if (lines.All(IsOrderedItem))
            {
                html.Append("<ol>");
                foreach (var line in lines)
                {
                    var dot = line.IndexOf(". ", StringComparison.Ordinal);
                    var text = line[(dot + 2)..].Trim();
                    html.Append("<li>").Append(FormatInline(WebUtility.HtmlEncode(text))).Append("</li>");
                }

                html.Append("</ol>");
                continue;
            }

            if (lines.Count == 1 && lines[0].StartsWith("## ", StringComparison.Ordinal))
            {
                html.Append("<h2>").Append(FormatInline(WebUtility.HtmlEncode(lines[0][3..].Trim()))).Append("</h2>");
                continue;
            }

            html.Append("<p>");
            html.Append(string.Join("<br />", lines.Select(line => FormatInline(WebUtility.HtmlEncode(line)))));
            html.Append("</p>");
        }

        return html.ToString();
    }

    // A numbered step: a 1–2 digit number followed by ". ". (The length cap
    // keeps a year at the start of a line, e.g. "2026. ...", out of lists.)
    private static bool IsOrderedItem(string line)
    {
        var dot = line.IndexOf(". ", StringComparison.Ordinal);
        return dot is 1 or 2 && line[..dot].All(char.IsDigit);
    }

    // Inline formatting on already-encoded text: [text](url) links (site
    // paths and http(s) URLs only) and **bold**. Runs after encoding, so no
    // raw HTML from the source can pass through.
    private static string FormatInline(string encoded)
    {
        var withLinks = LinkPattern.Replace(encoded, match =>
        {
            var url = match.Groups[2].Value;
            if (!url.StartsWith("/", StringComparison.Ordinal)
                && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                return match.Value;
            }
            return $"<a href=\"{url}\">{match.Groups[1].Value}</a>";
        });
        return BoldPattern.Replace(withLinks, "<strong>$1</strong>");
    }
}
