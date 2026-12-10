using System.Globalization;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using WapdaBill.Models;

namespace WapdaBill.Services;

/// <summary>
/// Builds the bill PDF in two parts, exactly as the user asked:
/// the bill information on top, and the actual official bill below it.
/// The bill below is the full official PITC bill document (the same document
/// shown in the result-page iframe): consumer and meter detail, the charges
/// breakdown, dates, late-payment tiers and bill history — all parsed from
/// the PITC record by PitcBillService. A field the record does not carry is
/// simply left out; nothing is invented. When no full bill was parsed, the
/// PDF falls back to the information part alone. Standard Helvetica only —
/// no font files, no headless browser, nothing extra to install on the VPS.
/// </summary>
public sealed class BillPdfService
{
    private const double Margin = 48;
    private const double PageHeight = 842; // A4
    private const double ContentWidth = 595 - Margin * 2; // A4 width 595pt
    private static readonly XColor Green = XColor.FromArgb(0x15, 0x9A, 0x12);
    private static readonly XColor DarkGreen = XColor.FromArgb(0x0E, 0x6B, 0x0C);
    private static readonly XColor Ink = XColor.FromArgb(0x1F, 0x2A, 0x1F);
    private static readonly XColor Muted = XColor.FromArgb(0x5A, 0x6B, 0x5A);
    private static readonly XColor Line = XColor.FromArgb(0xE3, 0xE8, 0xE3);
    private static readonly XColor SoftGreen = XColor.FromArgb(0xEE, 0xF7, 0xED);
    private static readonly XColor SoftGrey = XColor.FromArgb(0xF4, 0xF6, 0xF4);

    public byte[] Build(BillSummary summary, DiscoCompany disco, string number, string ruUsed, BillDetail? detail = null, byte[]? billPhoto = null)
    {
        var doc = new PdfDocument();
        doc.Info.Title = $"{disco.ShortName} Duplicate Bill — {number}";
        doc.Info.Author = "iWAPDA Bills";

        using var canvas = new Canvas(doc);
        var gfx = canvas.Gfx;
        var y = Margin;

        // ---- Header ----
        gfx.DrawString("iWAPDA Bills", new XFont("Helvetica", 20, XFontStyle.Bold), new XSolidBrush(Green), Margin, y);
        y += 26;
        gfx.DrawString("Duplicate Electricity Bill", new XFont("Helvetica", 14, XFontStyle.Regular), new XSolidBrush(Ink), Margin, y);
        y += 20;
        gfx.DrawString(Fit(gfx, disco.FullName, 11, ContentWidth), new XFont("Helvetica", 11, XFontStyle.Regular), new XSolidBrush(Muted), Margin, y);
        y += 10;
        gfx.DrawLine(new XPen(Green, 2), Margin, y, Margin + ContentWidth, y);
        y += 22;
        canvas.Y = y;

        // ---- Part 1: bill information ----
        Section(canvas, "Bill information");
        if (!string.IsNullOrWhiteSpace(summary.PayableWithin))
        {
            var boxHeight = string.IsNullOrWhiteSpace(summary.DueDate) ? 58 : 74;
            canvas.Ensure(boxHeight + 8);
            gfx = canvas.Gfx;
            y = canvas.Y;
            gfx.DrawRectangle(new XSolidBrush(SoftGreen), Margin, y, ContentWidth, boxHeight);
            gfx.DrawString("Payable within due date", new XFont("Helvetica", 10, XFontStyle.Regular), new XSolidBrush(Muted), Margin + 14, y + 8);
            gfx.DrawString("Rs " + summary.PayableWithin.Trim(), new XFont("Helvetica", 20, XFontStyle.Bold), new XSolidBrush(Green), Margin + 14, y + 26);
            if (!string.IsNullOrWhiteSpace(summary.DueDate))
            {
                gfx.DrawString("Due date: " + summary.DueDate.Trim(), new XFont("Helvetica", 11, XFontStyle.Regular), new XSolidBrush(Ink), Margin + 14, y + 52);
            }
            canvas.Y = y + boxHeight + 18;
        }

        var reference = string.IsNullOrWhiteSpace(summary.Reference) ? number : summary.Reference.Trim();
        var rows = new List<(string Label, string? Value, bool Bold)>
        {
            ("Consumer name", summary.Name, true),
            ("Reference number", reference, true),
            ("Consumer ID", summary.ConsumerId, true),
            ("Bill month", summary.BillMonth, true),
            ("Due date", summary.DueDate, true),
            ("Payable within due date", string.IsNullOrWhiteSpace(summary.PayableWithin) ? null : "Rs " + summary.PayableWithin.Trim(), true),
            ("Payable after due date", string.IsNullOrWhiteSpace(summary.PayableAfter) ? null : "Rs " + summary.PayableAfter.Trim(), true),
            ("Units used", summary.Units, true),
            ("Reference code", string.IsNullOrWhiteSpace(ruUsed) ? null : (ruUsed.Equals("R", StringComparison.OrdinalIgnoreCase) ? "R" : "U"), true)
        };
        foreach (var (label, value, bold) in rows)
        {
            DrawRow(canvas, label, value, bold);
        }

        // ---- Part 2: the actual bill ----
        if (detail is not null)
        {
            canvas.Y += 10;
            canvas.Ensure(60);
            Section(canvas, "Official duplicate bill");
            gfx = canvas.Gfx;
            y = canvas.Y;
            gfx.DrawString("Source: PITC duplicate-bill portal", new XFont("Helvetica", 9, XFontStyle.Regular), new XSolidBrush(Muted), Margin, y);
            canvas.Y = y + 18;

            // Bill head.
            canvas.Ensure(64);
            gfx = canvas.Gfx;
            y = canvas.Y;
            gfx.DrawRectangle(new XSolidBrush(SoftGrey), Margin, y, ContentWidth, 56);
            gfx.DrawString(Fit(gfx, disco.FullName, 12, ContentWidth - 28), new XFont("Helvetica", 12, XFontStyle.Bold), new XSolidBrush(DarkGreen), Margin + 14, y + 14);
            gfx.DrawString("ELECTRICITY CONSUMER BILL", new XFont("Helvetica", 11, XFontStyle.Bold), new XSolidBrush(Ink), Margin + 14, y + 32);
            var headBits = new List<string>();
            if (!string.IsNullOrWhiteSpace(summary.BillMonth)) headBits.Add("Bill month: " + summary.BillMonth.Trim());
            if (!string.IsNullOrWhiteSpace(detail.ReadingDate)) headBits.Add("Reading date: " + detail.ReadingDate);
            if (!string.IsNullOrWhiteSpace(detail.IssueDate)) headBits.Add("Issue date: " + detail.IssueDate);
            if (!string.IsNullOrWhiteSpace(summary.DueDate)) headBits.Add("Due date: " + summary.DueDate.Trim());
            if (headBits.Count > 0)
            {
                gfx.DrawString(Fit(gfx, string.Join("  ·  ", headBits), 9.5, ContentWidth - 28), new XFont("Helvetica", 9.5, XFontStyle.Regular), new XSolidBrush(Muted), Margin + 14, y + 48);
            }
            canvas.Y = y + 56 + 14;

            // Consumer detail.
            SubSection(canvas, "Consumer detail");
            DrawRow(canvas, "Consumer name", summary.Name, true);
            DrawRow(canvas, "Reference number", reference, true);
            DrawRow(canvas, "Consumer ID", summary.ConsumerId, true);
            DrawRow(canvas, "Feeder", detail.Feeder, false);
            DrawRow(canvas, "Sub division", detail.SubDivision, false);
            DrawRow(canvas, "Category", detail.Category, false);
            DrawRow(canvas, "Tariff category", detail.TariffCategory, false);
            DrawRow(canvas, "Sanctioned load", detail.SanLoad, false);
            DrawRow(canvas, "Tariff", detail.Tariff, false);
            DrawRow(canvas, "Connection date", detail.ConnectionDate, false);

            // Meter information.
            SubSection(canvas, "Meter information");
            DrawRow(canvas, "Meter no.", detail.MeterNo, true);
            DrawRow(canvas, "MF", detail.MF, false);
            DrawRow(canvas, "Previous reading", detail.PreviousReading, true);
            DrawRow(canvas, "Present reading", detail.PresentReading, true);
            DrawRow(canvas, "Units consumed", summary.Units, true);

            // Charges breakdown.
            SubSection(canvas, "Bill charges (Rs.)");
            DrawCharge(canvas, "Total electricity charges", detail.TotalElectricityCharges, false);
            DrawCharge(canvas, "Subsidies", detail.Subsidies, false);
            DrawCharge(canvas, "Net electricity charges", detail.NetElectricityCharges, false);
            DrawCharge(canvas, "Taxes", detail.Taxes, false);
            DrawCharge(canvas, "Current bill", detail.CurrentBill, true);
            DrawCharge(canvas, "Arrears", detail.Arrears, false);
            DrawCharge(canvas, "Installment", detail.Installment, false);
            DrawCharge(canvas, "Adjustments", detail.Adjustments, false);
            DrawCharge(canvas, "W.E credit", detail.WECredit, false);
            DrawCharge(canvas, "Lock open credit", detail.LockOpenCredit, false);
            DrawCharge(canvas, "Total FPA", detail.TotalFPA, false);
            DrawCharge(canvas, "Grand total", detail.GrandTotal, true, true);

            // Payment.
            SubSection(canvas, "Payment");
            DrawRow(canvas, "Payable within due date", string.IsNullOrWhiteSpace(summary.PayableWithin) ? null : "Rs " + summary.PayableWithin.Trim(), true);
            DrawRow(canvas, "Due date", summary.DueDate, true);
            DrawRow(canvas, "Payable after — till 30 days", Money(detail.PayableAfterTill30), true);
            DrawRow(canvas, "Late surcharge — till 30 days", Money(detail.SurchargeTill30), false);
            DrawRow(canvas, "Payable after — after 30 days", Money(detail.PayableAfter30Plus), true);
            DrawRow(canvas, "Late surcharge — after 30 days", Money(detail.SurchargeAfter30), false);
            DrawRow(canvas, "Amount paid", Money(detail.AmountPaid), true);
            DrawRow(canvas, "Payment date", detail.PaymentDate, false);

            // Bill history.
            if (detail.History.Count > 0)
            {
                SubSection(canvas, "Bill history");
                canvas.Ensure(20);
                gfx = canvas.Gfx;
                y = canvas.Y;
                var tableFont = new XFont("Helvetica", 9.5, XFontStyle.Bold);
                var cols = new[] { ("Month", 90.0), ("Status", 70.0), ("Units", 80.0), ("Bill (Rs.)", 120.0), ("Payment (Rs.)", 139.0) };
                var x = Margin;
                foreach (var (head, w) in cols)
                {
                    gfx.DrawString(head, tableFont, new XSolidBrush(Muted), x, y);
                    x += w;
                }
                canvas.Y = y + 6;
                gfx.DrawLine(new XPen(Line, 0.5), Margin, canvas.Y, Margin + ContentWidth, canvas.Y);
                canvas.Y += 10;
                var cellFont = new XFont("Helvetica", 9.5, XFontStyle.Regular);
                foreach (var row in detail.History)
                {
                    canvas.Ensure(18);
                    gfx = canvas.Gfx;
                    y = canvas.Y;
                    x = Margin;
                    var cells = new[] { row.Month, row.Status, row.Units, row.Bill, row.Payment };
                    for (var i = 0; i < cells.Length; i++)
                    {
                        gfx.DrawString(Fit(gfx, cells[i], 9.5, cols[i].Item2 - 8), cellFont, new XSolidBrush(Ink), x, y);
                        x += cols[i].Item2;
                    }
                    canvas.Y = y + 8;
                    gfx.DrawLine(new XPen(Line, 0.5), Margin, canvas.Y, Margin + ContentWidth, canvas.Y);
                    canvas.Y += 8;
                }
            }
        }

        // ---- Footer ----
        canvas.Ensure(40);
        gfx = canvas.Gfx;
        var footer = detail is null
            ? $"Generated on {GeneratedAtText()} · This PDF lists the bill details returned by the official PITC record."
            : billPhoto is { Length: > 0 }
                ? $"Generated on {GeneratedAtText()} · Bill information above, the full official bill below, as returned by the PITC record, and a photo of the original bill at the end."
                : $"Generated on {GeneratedAtText()} · Bill information above, and the full official bill below, as returned by the PITC record.";
        DrawWrapped(gfx, footer, new XFont("Helvetica", 8.5, XFontStyle.Regular), new XSolidBrush(Muted), Margin, canvas.Y, ContentWidth);

        // ---- Part 3: photo of the original bill ----
        if (billPhoto is { Length: > 0 })
        {
            AddBillPhotoPages(canvas, billPhoto);
        }

        using var stream = new MemoryStream();
        doc.Save(stream);
        return stream.ToArray();
    }

    private static string? Money(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : "Rs " + value.Trim();

    private static void Section(Canvas canvas, string title)
    {
        canvas.Ensure(30);
        var gfx = canvas.Gfx;
        var y = canvas.Y;
        gfx.DrawString(title, new XFont("Helvetica", 13, XFontStyle.Bold), new XSolidBrush(DarkGreen), Margin, y);
        canvas.Y = y + 6;
        gfx.DrawLine(new XPen(Green, 1.5), Margin, canvas.Y, Margin + ContentWidth, canvas.Y);
        canvas.Y += 14;
    }

    private static void SubSection(Canvas canvas, string title)
    {
        canvas.Ensure(26);
        var gfx = canvas.Gfx;
        var y = canvas.Y;
        gfx.DrawString(title, new XFont("Helvetica", 11, XFontStyle.Bold), new XSolidBrush(Ink), Margin, y);
        canvas.Y = y + 14;
    }

    /// <summary>Label/value row; long values wrap instead of running off the page.</summary>
    private static void DrawRow(Canvas canvas, string label, string? value, bool boldValue)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var labelFont = new XFont("Helvetica", 10, XFontStyle.Regular);
        var valueFont = new XFont("Helvetica", 11, boldValue ? XFontStyle.Bold : XFontStyle.Regular);
        var lines = WrapLines(canvas.Gfx, value.Trim(), valueFont, ContentWidth - 180);
        var height = Math.Max(18, lines.Count * 14 + 4);
        canvas.Ensure(height + 10);
        var gfx = canvas.Gfx;
        var y = canvas.Y;
        gfx.DrawString(label, labelFont, new XSolidBrush(Muted), Margin, y);
        var lineY = y;
        foreach (var line in lines)
        {
            gfx.DrawString(line, valueFont, new XSolidBrush(Ink), Margin + 180, lineY);
            lineY += 14;
        }
        canvas.Y = y + height;
        gfx.DrawLine(new XPen(Line, 0.5), Margin, canvas.Y, Margin + ContentWidth, canvas.Y);
        canvas.Y += 10;
    }

    /// <summary>Charges row: label on the left, amount right-aligned.</summary>
    private static void DrawCharge(Canvas canvas, string label, string? value, bool bold, bool grand = false)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var labelFont = new XFont("Helvetica", 10, bold ? XFontStyle.Bold : XFontStyle.Regular);
        var valueFont = new XFont("Helvetica", 11, bold ? XFontStyle.Bold : XFontStyle.Regular);
        canvas.Ensure(28);
        var gfx = canvas.Gfx;
        var y = canvas.Y;
        if (grand)
        {
            gfx.DrawLine(new XPen(Ink, 1), Margin, y - 10, Margin + ContentWidth, y - 10);
        }
        gfx.DrawString(label, labelFont, new XSolidBrush(Ink), Margin, y);
        var text = value.Trim();
        var width = gfx.MeasureString(text, valueFont).Width;
        gfx.DrawString(text, valueFont, new XSolidBrush(Ink), Margin + ContentWidth - width, y);
        canvas.Y = y + 18;
        gfx.DrawLine(new XPen(Line, 0.5), Margin, canvas.Y, Margin + ContentWidth, canvas.Y);
        canvas.Y += 10;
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

    private static List<string> WrapLines(XGraphics gfx, string text, XFont font, double maxWidth)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (gfx.MeasureString(candidate, font).Width > maxWidth && line.Length > 0)
            {
                lines.Add(line);
                line = word;
            }
            else
            {
                line = candidate;
            }
        }

        if (line.Length > 0)
        {
            lines.Add(line);
        }

        return lines;
    }

    private static void DrawWrapped(XGraphics gfx, string text, XFont font, XBrush brush, double x, double y, double width)
    {
        var lineY = y;
        foreach (var line in WrapLines(gfx, text, font, width))
        {
            gfx.DrawString(line, font, brush, x, lineY);
            lineY += 13;
        }
    }

    /// <summary>Original-bill photo pages: the PNG captured from the
    /// result-page bill (the same document shown in the iframe), drawn at
    /// full content width and sliced across A4 pages. A corrupt image is
    /// skipped, never breaking the PDF. The image is not disposed here: the
    /// document reads it lazily at Save time.</summary>
    private static void AddBillPhotoPages(Canvas canvas, byte[] photo)
    {
        XImage image;
        try
        {
            image = XImage.FromStream(() => new MemoryStream(photo));
        }
        catch
        {
            return;
        }

        if (image.PixelWidth <= 0 || image.PixelHeight <= 0)
        {
            return;
        }

        var drawnHeight = ContentWidth * image.PixelHeight / image.PixelWidth;
        var offset = 0.0;
        var pageIndex = 0;
        while (offset < drawnHeight && pageIndex < 20)
        {
            canvas.NewPage();
            var gfx = canvas.Gfx;
            var top = Margin;
            if (pageIndex == 0)
            {
                gfx.DrawString("Original bill (photo)", new XFont("Helvetica", 13, XFontStyle.Bold), new XSolidBrush(DarkGreen), Margin, Margin);
                gfx.DrawString("As shown on the PITC duplicate-bill portal.", new XFont("Helvetica", 9, XFontStyle.Regular), new XSolidBrush(Muted), Margin, Margin + 16);
                top = Margin + 28;
            }
            gfx.DrawImage(image, Margin, top - offset, ContentWidth, drawnHeight);
            offset += (PageHeight - Margin) - top;
            pageIndex++;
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

    /// <summary>Tracks the current page and vertical position; adds a new A4 page when space runs out.</summary>
    private sealed class Canvas : IDisposable
    {
        private readonly PdfDocument _doc;
        private XGraphics? _gfx;

        public Canvas(PdfDocument doc)
        {
            _doc = doc;
            NewPage();
        }

        public XGraphics Gfx => _gfx!;
        public double Y { get; set; }

        public void NewPage()
        {
            _gfx?.Dispose();
            var page = _doc.AddPage();
            page.Size = PdfSharpCore.PageSize.A4;
            _gfx = XGraphics.FromPdfPage(page);
            Y = Margin;
        }

        public void Ensure(double height)
        {
            if (Y + height > PageHeight - Margin)
            {
                NewPage();
            }
        }

        public void Dispose() => _gfx?.Dispose();
    }
}
