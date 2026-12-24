using System.Net;
using System.Text.RegularExpressions;

namespace WapdaBill.Services;

/// <summary>
/// Guide article bodies. Existing guides are written in the old plain-text
/// format (## headings, **bold**, [text](url) links) and rendered through
/// <see cref="PlainText.ToHtml"/>. Since the rich text editor (Saad
/// 2026-12-12) the admin writes HTML instead. Both must render: a body that
/// contains HTML block tags is editor HTML and renders as-is; anything else
/// is an old plain-text guide and goes through the old converter, so no
/// existing guide changes appearance until someone edits it.
/// </summary>
public static class GuideBody
{
    private static readonly Regex HtmlBlock = new(
        @"<\s*(p|h[1-6]|ul|ol|li|table|blockquote|div|figure|img|hr)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>True when the stored body is editor HTML, not old plain text.</summary>
    public static bool IsHtml(string? body) =>
        !string.IsNullOrWhiteSpace(body) && HtmlBlock.IsMatch(body);

    /// <summary>Front-end HTML for a guide body, whichever format it is stored in.</summary>
    public static string Render(string? body) =>
        IsHtml(body) ? body! : PlainText.ToHtml(body);

    /// <summary>
    /// HTML to load into the rich text editor. An old plain-text guide is
    /// converted with the same converter the front end uses today, so the
    /// team sees (and then saves) exactly what visitors see now — no ##
    /// signs, no lost formatting.
    /// </summary>
    public static string ToEditorHtml(string? body) =>
        IsHtml(body) ? body! : PlainText.ToHtml(body);

    /// <summary>
    /// Split a guide's embedded "Frequently asked questions" section out of
    /// the article body (Saad 2026-12-24). Guides must show FAQs in the one
    /// standard FAQ design (image beside the accordion, above Related
    /// Guides) like every other page — not as plain bold paragraphs inside
    /// the description card. Handles both stored formats: old plain text
    /// (## heading, **Question?**, answer paragraphs) and editor HTML
    /// (h2 heading, then strong/h3 questions with answer paragraphs).
    /// Returns the body without the FAQ section plus the parsed FAQs; when
    /// there is no FAQ section the body is returned unchanged.
    /// </summary>
    public static (string Body, IReadOnlyList<FaqItem> Faqs) ExtractFaqs(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return (body ?? string.Empty, Array.Empty<FaqItem>());
        return IsHtml(body) ? ExtractHtmlFaqs(body) : ExtractPlainFaqs(body);
    }

    private static (string, IReadOnlyList<FaqItem>) ExtractPlainFaqs(string body)
    {
        var heading = Regex.Match(body,
            @"(?im)^#{1,3}\s*Frequently asked questions\s*$");
        if (!heading.Success)
            return (body, Array.Empty<FaqItem>());

        var rest = body[(heading.Index + heading.Length)..];
        var next = Regex.Match(rest, @"(?m)^#{1,3}\s+\S");
        var section = next.Success ? rest[..next.Index] : rest;
        var tail = next.Success ? rest[next.Index..] : string.Empty;

        var faqs = new List<FaqItem>();
        // **Question?** followed by one or more answer paragraphs.
        foreach (Match m in Regex.Matches(section,
                     @"\*\*(?<q>[^*]+?\?)\*\*\s*(?<a>.*?)(?=\n\s*\*\*[^*]+?\?\*\*|\z)",
                     RegexOptions.Singleline))
        {
            var q = CleanPlain(m.Groups["q"].Value);
            var a = CleanPlain(m.Groups["a"].Value);
            if (q.Length > 0 && a.Length > 0)
                faqs.Add(new FaqItem(q, a));
        }
        if (faqs.Count == 0)
            return (body, Array.Empty<FaqItem>());

        var stripped = (body[..heading.Index].TrimEnd() + "\n\n" + tail.TrimStart()).Trim();
        return (stripped, faqs);
    }

    private static (string, IReadOnlyList<FaqItem>) ExtractHtmlFaqs(string body)
    {
        var heading = Regex.Match(body,
            @"<h[1-3][^>]*>\s*(?:<[^>]+>\s*)*Frequently asked questions\s*(?:</[^>]+>\s*)*</h[1-3]>",
            RegexOptions.IgnoreCase);
        if (!heading.Success)
            return (body, Array.Empty<FaqItem>());

        var rest = body[(heading.Index + heading.Length)..];
        var next = Regex.Match(rest, @"<h[12][^>]*>", RegexOptions.IgnoreCase);
        var section = next.Success ? rest[..next.Index] : rest;
        var tail = next.Success ? rest[next.Index..] : string.Empty;

        var faqs = new List<FaqItem>();
        // Question as <p><strong>Q?</strong></p> or <h3>Q?</h3>, answer
        // paragraphs until the next question.
        foreach (Match m in Regex.Matches(section,
                     @"(?:<p[^>]*>\s*<(?:strong|b)>(?<q>.*?\?)</(?:strong|b)>\s*</p>|<h[3-6][^>]*>(?<q2>.*?\?)</h[3-6]>)\s*(?<a>.*?)(?=<p[^>]*>\s*<(?:strong|b)>.*?\?</(?:strong|b)>\s*</p>|<h[3-6][^>]*>.*?\?</h[3-6]>|\z)",
                     RegexOptions.Singleline | RegexOptions.IgnoreCase))
        {
            var q = CleanHtml(m.Groups["q"].Success ? m.Groups["q"].Value : m.Groups["q2"].Value);
            var a = CleanHtml(m.Groups["a"].Value);
            if (q.Length > 0 && a.Length > 0)
                faqs.Add(new FaqItem(q, a));
        }
        if (faqs.Count == 0)
            return (body, Array.Empty<FaqItem>());

        var stripped = (body[..heading.Index].TrimEnd() + tail).Trim();
        return (stripped, faqs);
    }

    private static string CleanPlain(string text)
    {
        var t = Regex.Replace(text, @"\[([^\]]+)\]\([^)]*\)", "$1");
        t = t.Replace("**", string.Empty).Replace("__", string.Empty);
        t = Regex.Replace(t, @"(?m)^\s*[-*]\s+", string.Empty);
        return Regex.Replace(t, @"\s+", " ").Trim();
    }

    private static string CleanHtml(string html)
    {
        var t = Regex.Replace(html, @"</(p|li|div)>", " ", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"<[^>]+>", string.Empty);
        return Regex.Replace(WebUtility.HtmlDecode(t), @"\s+", " ").Trim();
    }
}
