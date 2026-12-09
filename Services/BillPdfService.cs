using System.Globalization;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using WapdaBill.Models;

namespace WapdaBill.Services;

/// <summary>
/// Builds a clean duplicate-bill summary PDF from the eight real fields
/// the backend returns (BillSummary). It is NOT the full PITC bill layout:
/// the backend only exposes those eight fields, so the PDF lists them and
/// points at the full bill page for the complete document. Standard
/// Helvetica only — no font files, no headless browser, nothing extra to
/// install on the VPS.
/// </summary>
public sealed class BillPdfService
{
    private const double Margin = 48;
    private const double ContentWidth = 595 - Margin * 2; // A4 width 595pt
    private static readonly XColor Green = XColor.FromArgb(0x15, 0x9A, 0x12);
    private static readonly XColor Ink = XColor.FromArgb(0x1F, 0x2A, 0x1F);
    private static readonly XColor Muted = XColor.FromArgb(0x5A, 0x6B, 0x5A);
    private static readonly XColor Line = XColor.FromArgb(0xE3, 0xE8, 0xE3);
    private static readonly XColor SoftGreen = XColor.FromArgb(0xEE, 0xF7, 0xED);

    public byte[] Build(BillSummary summary, DiscoCompany disco, string number, string ruUsed)
    {
        var doc = new PdfDocument();
        doc.Info.Title = $"{disco.ShortName} Duplicate Bill — {number}";
        doc.Info.Author = "iWAPDA Bills";

        var page = doc.AddPage();
        page.Size = PdfSharpCore.PageSize.A4;
        using var gfx = XGraphics.FromPdfPage(page);

        var y = Margin;

        // Header.
        gfx.DrawString("iWAPDA Bills", new XFont("Helvetica", 20, XFontStyle.Bold), new XSolidBrush(Green), Margin, y);
        y += 26;
        gfx.DrawString("Duplicate Electricity Bill", new XFont("Helvetica", 14, XFontStyle.Regular), new XSolidBrush(Ink), Margin, y);
        y += 20;
        gfx.DrawString(Fit(gfx, disco.FullName, 11, ContentWidth), new XFont("Helvetica", 11, XFontStyle.Regular), new XSolidBrush(Muted), Margin, y);
        y += 10;
        gfx.DrawLine(new XPen(Green, 2), Margin, y, Margin + ContentWidth, y);
        y += 22;

        // Payable-within highlight box (only when the amount exists).
        if (!string.IsNullOrWhiteSpace(summary.PayableWithin))
        {
            var boxHeight = string.IsNullOrWhiteSpace(summary.DueDate) ? 58 : 74;
            gfx.DrawRectangle(new XSolidBrush(SoftGreen), Margin, y, ContentWidth, boxHeight);
            gfx.DrawString("Payable within due date", new XFont("Helvetica", 10, XFontStyle.Regular), new XSolidBrush(Muted), Margin + 14, y + 8);
            gfx.DrawString("Rs " + summary.PayableWithin.Trim(), new XFont("Helvetica", 20, XFontStyle.Bold), new XSolidBrush(Green), Margin + 14, y + 26);
            if (!string.IsNullOrWhiteSpace(summary.DueDate))
            {
                gfx.DrawString("Due date: " + summary.DueDate.Trim(), new XFont("Helvetica", 11, XFontStyle.Regular), new XSolidBrush(Ink), Margin + 14, y + 52);
            }
            y += boxHeight + 18;
        }

        // Detail rows — only fields the official record actually returned.
        var rows = new List<(string Label, string? Value)>();
        var reference = string.IsNullOrWhiteSpace(summary.Reference) ? number : summary.Reference.Trim();
        rows.Add(("Consumer name", summary.Name));
        rows.Add(("Reference number", reference));
        rows.Add(("Consumer ID", summary.ConsumerId));
        rows.Add(("Bill month", summary.BillMonth));
        rows.Add(("Due date", summary.DueDate));
        rows.Add(("Payable within due date", string.IsNullOrWhiteSpace(summary.PayableWithin) ? null : "Rs " + summary.PayableWithin.Trim()));
        rows.Add(("Payable after due date", string.IsNullOrWhiteSpace(summary.PayableAfter) ? null : "Rs " + summary.PayableAfter.Trim()));
        rows.Add(("Units used", summary.Units));
        rows.Add(("Reference code", string.IsNullOrWhiteSpace(ruUsed) ? null : (ruUsed.Equals("R", StringComparison.OrdinalIgnoreCase) ? "R" : "U")));

        var labelFont = new XFont("Helvetica", 10, XFontStyle.Regular);
        var valueFont = new XFont("Helvetica", 11, XFontStyle.Bold);
        foreach (var (label, value) in rows)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            gfx.DrawString(label, labelFont, new XSolidBrush(Muted), Margin, y);
            gfx.DrawString(Fit(gfx, value.Trim(), 11, ContentWidth - 180), valueFont, new XSolidBrush(Ink), Margin + 180, y);
            y += 18;
            gfx.DrawLine(new XPen(Line, 0.5), Margin, y, Margin + ContentWidth, y);
            y += 10;
        }

        // Footer.
        var footer = $"Generated on {GeneratedAtText()} · This PDF lists the bill details returned by the official PITC record. " +
                     "View the complete bill on the full bill page.";
        DrawWrapped(gfx, footer, new XFont("Helvetica", 8.5, XFontStyle.Regular), new XSolidBrush(Muted), Margin, 842 - Margin - 28, ContentWidth);

        using var stream = new MemoryStream();
        doc.Save(stream);
        return stream.ToArray();
    }

    /// <summary>Truncates with an ellipsis so long names/values never run off the page.</summary>
    private static string Fit(XGraphics gfx, string text, double size, double maxWidth)
    {
        var font = new XFont("Helvetica", size, XFontStyle.Regular);
        if (gfx.MeasureString(text, font).Width <= maxWidth)
        {
            return text;
        }

        var cut = text;
        while (cut.Length > 1 && gfx.MeasureString(cut + "…", font).Width > maxWidth)
        {
            cut = cut[..^1];
        }

        return cut + "…";
    }

    private static void DrawWrapped(XGraphics gfx, string text, XFont font, XBrush brush, double x, double y, double width)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = "";
        var lineY = y;
        foreach (var word in words)
        {
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (gfx.MeasureString(candidate, font).Width > width && line.Length > 0)
            {
                gfx.DrawString(line, font, brush, x, lineY);
                lineY += 13;
                line = word;
            }
            else
            {
                line = candidate;
            }
        }

        if (line.Length > 0)
        {
            gfx.DrawString(line, font, brush, x, lineY);
        }
    }

    private static string GeneratedAtText()
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Karachi");
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz)
                .ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture) + " PKT";
        }
        catch (TimeZoneNotFoundException)
        {
            return DateTime.UtcNow.ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture) + " UTC";
        }
    }
}
