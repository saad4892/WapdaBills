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
}
