using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Tests;

/// <summary>
/// Tests for the clean duplicate-bill summary PDF (GET /Bill/Download).
/// The PDF lists only the eight real fields the PITC record returns —
/// it is not the full PITC bill layout, and no test asserts otherwise.
/// </summary>
public sealed class BillPdfTests
{
    private static DiscoCompany Lesco() => new()
    {
        Code = "lesco",
        ShortName = "LESCO",
        FullName = "Lahore Electric Supply Company",
        Regions = ["Punjab"],
        Coverage = "Lahore, Kasur, Sheikhupura, Nankana Sahib, Okara",
        Color = "#159a12"
    };

    private static BillSummary Summary() => new()
    {
        Name = "Nafeesa Khatoon Siddiqui",
        Reference = "04115111184500",
        ConsumerId = "7302370",
        BillMonth = "01-Nov-26",
        DueDate = "25 NOV 26",
        PayableWithin = "1784",
        PayableAfter = "1823",
        Units = "19"
    };

    [Fact]
    public void Build_ReturnsValidPdfBytes()
    {
        var service = new BillPdfService();
        var pdf = service.Build(Summary(), Lesco(), "04115111184500", "U");

        Assert.NotNull(pdf);
        Assert.True(pdf.Length > 500, "PDF should be a real document, not an empty shell.");
        Assert.Equal((byte)'%', pdf[0]);
        Assert.Equal((byte)'P', pdf[1]);
        Assert.Equal((byte)'D', pdf[2]);
        Assert.Equal((byte)'F', pdf[3]);
        Assert.Equal((byte)'-', pdf[4]);
    }

    [Fact]
    public void Build_WithEmptyFields_StillReturnsValidPdf()
    {
        var service = new BillPdfService();
        var empty = new BillSummary { Reference = "04115111184500" };
        var pdf = service.Build(empty, Lesco(), "04115111184500", "R");

        Assert.True(pdf.Length > 500);
        Assert.Equal((byte)'%', pdf[0]);
        Assert.Equal((byte)'P', pdf[1]);
        Assert.Equal((byte)'D', pdf[2]);
        Assert.Equal((byte)'F', pdf[3]);
    }
}
