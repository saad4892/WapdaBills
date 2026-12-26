using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using WapdaBill.Services;
using Xunit.Abstractions;

namespace WapdaBill.Tests;

/// <summary>
/// Tests for the free-OCR CAPTCHA fix (segmented Tesseract solver). The tests
/// use the real saved PITC CAPTCHA images in docs/captcha-samples (ground
/// truths read by eye: captcha_0 MDXQBX, captcha_1 ZA246K, captcha_2 AYBY2G,
/// captcha_3 MW79XS, captcha_4 VVV4M7). The solver tests assert the pipeline
/// runs and returns well-formed 6-char codes — never perfect reads, because
/// OCR accuracy is imperfect by nature. On a machine without tesseract
/// installed the solver tests are no-ops (the solver reports Available =
/// false there, e.g. a fresh Windows dev machine or the VPS before
/// `apt-get install tesseract-ocr`).
/// </summary>
public sealed class CaptchaTests
{
    private readonly ITestOutputHelper _output;

    public CaptchaTests(ITestOutputHelper output)
    {
        _output = output;
    }

    // ---------- CaptchaImage segmentation ----------

    [Fact]
    public void Segmentation_FindsSixCharacters_OnAllSavedSamples()
    {
        foreach (var name in new[] { "captcha_0.png", "captcha_1.png", "captcha_2.png", "captcha_3.png", "captcha_4.png" })
        {
            var image = CaptchaImage.DecodePng(File.ReadAllBytes(SamplePath(name)));
            Assert.NotNull(image);
            Assert.Equal(200, image!.Width);
            Assert.Equal(60, image.Height);
            var components = CaptchaImage.FindComponents(image.Threshold(100))
                .Where(c => c.Area >= 8)
                .ToList();
            var merged = CaptchaImage.MergeComponents(components);
            if (merged.Count != 6)
            {
                merged = CaptchaImage.MergeComponents(components, xGap: 8, yGap: 4);
            }

            Assert.Equal(6, merged.Count);
        }
    }

    [Fact]
    public void CaptchaImage_DecodeEncode_RoundTripKeepsDimensions()
    {
        var image = CaptchaImage.DecodePng(File.ReadAllBytes(SamplePath("captcha_0.png")));
        Assert.NotNull(image);
        var roundTripped = CaptchaImage.DecodePng(image!.EncodePng());
        Assert.NotNull(roundTripped);
        Assert.Equal(image.Width, roundTripped!.Width);
        Assert.Equal(image.Height, roundTripped.Height);
    }

    [Fact]
    public void CaptchaImage_DecodePng_RejectsGarbage()
    {
        Assert.Null(CaptchaImage.DecodePng([]));
        Assert.Null(CaptchaImage.DecodePng(new byte[] { 1, 2, 3, 4, 5 }));
    }

    // ---------- IsCaptchaError ----------

    [Theory]
    [InlineData("<div>Invalid CAPTCHA code. Please try again.</div>", true)]
    [InlineData("CAPTCHA is required", false)]
    [InlineData("invalid captcha code", true)]
    [InlineData("<div class=\"payable-card-amount\">Rs 1,234</div>", false)]
    [InlineData("Given Ref/App No is invalid", false)]
    [InlineData("", false)]
    public void IsCaptchaError_ClassifiesResponses(string html, bool expected)
    {
        Assert.Equal(expected, PitcBillService.IsCaptchaError(html));
    }

    // ---------- Proper error messages ----------

    [Theory]
    [InlineData("<div>Given Ref No does not belongs to MEPCO</div>", "does not belong to MEPCO")]
    [InlineData("<div>Invalid CAPTCHA code</div>", "could not read the security code")]
    [InlineData("<div>Given Ref/App No is invalid</div>", "reference number is invalid")]
    [InlineData("<div>No record found</div>", "No bill was found")]
    [InlineData("<div>Service unavailable, please try later</div>", "not responding right now")]
    public void ClassifyError_GivesClearMessage(string html, string expectedPart)
    {
        var company = WapdaBill.Services.DiscoCatalog.All.First(c => c.ShortName == "MEPCO");
        Assert.Contains(expectedPart, PitcBillService.ClassifyError(html, company, "refno"));
    }

    [Fact]
    public void TryNormalize_ShortReference_ExplainsFormat()
    {
        Assert.False(PitcBillService.TryNormalize("12345", "refno", "U", out _, out _, out var error));
        Assert.Contains("exactly 14 digits", error);
    }

    [Fact]
    public void TryNormalize_Ajked_Accepts18Digits_Rejects14()
    {
        var ajked = WapdaBill.Services.DiscoCatalog.Find("ajked")!;
        Assert.True(ajked.UsesPitc);
        Assert.Equal("ajkbill", ajked.PitcSlug);
        Assert.True(PitcBillService.TryNormalize(ajked, "123456789012345678", "refno", "R", out var number, out var ru, out _));
        Assert.Equal("123456789012345678", number);
        Assert.Equal("R", ru);
        Assert.False(PitcBillService.TryNormalize(ajked, "12345678901234", "refno", "U", out _, out _, out var error));
        Assert.Contains("exactly 18 digits", error);
    }

    [Fact]
    public void ProviderConfig_KeIs13DigitExternal_Mainland14()
    {
        var ke = WapdaBill.Services.DiscoCatalog.Find("ke")!;
        Assert.False(ke.UsesPitc);
        Assert.Equal(13, ke.Provider.ReferenceDigits);
        Assert.False(ke.Provider.UsesRu);
        Assert.All(WapdaBill.Services.DiscoCatalog.All.Where(c => c.Code is not ("ke" or "ajked")),
            c => Assert.Equal(14, c.Provider.ReferenceDigits));
    }

    // ---------- TesseractCaptchaSolver ----------

    [Fact]
    public async Task Solver_ReturnsWellFormedCode_OnSavedSamples()
    {
        var solver = CreateSolver();
        if (!solver.Available)
        {
            _output.WriteLine("tesseract not installed on this machine; solver test is a no-op.");
            return;
        }

        foreach (var name in new[] { "captcha_0.png", "captcha_1.png", "captcha_2.png", "captcha_3.png", "captcha_4.png" })
        {
            var code = await solver.SolveAsync(File.ReadAllBytes(SamplePath(name)), CancellationToken.None);
            _output.WriteLine($"{name}: solve={code}");
            if (code is not null)
            {
                Assert.Equal(6, code.Length);
                Assert.Matches("^[A-Z0-9]{6}$", code);
            }
        }
    }

    /// <summary>
    /// Regression test for the PROVEN segmented solver: on the 5 real saved
    /// samples it must read every code exactly (measured 5/5 with tesseract
    /// 5.3.4 on this VM). If this test fails, the solver regressed — do not
    /// weaken it to a well-formedness check.
    /// </summary>
    [Theory]
    [InlineData("captcha_0.png", "MDXQBX")]
    [InlineData("captcha_1.png", "ZA246K")]
    [InlineData("captcha_2.png", "AYBY2G")]
    [InlineData("captcha_3.png", "MW79XS")]
    [InlineData("captcha_4.png", "VVV4M7")]
    public async Task Solver_ReadsSavedSampleExactly(string name, string expected)
    {
        var solver = CreateSolver();
        if (!solver.Available)
        {
            _output.WriteLine("tesseract not installed on this machine; solver test is a no-op.");
            return;
        }

        var code = await solver.SolveAsync(File.ReadAllBytes(SamplePath(name)), CancellationToken.None);
        _output.WriteLine($"{name}: solve={code} expected={expected}");
        Assert.Equal(expected, code);
    }

    [Fact]
    public async Task Solver_ReturnsNull_ForEmptyAndGarbageImages()
    {
        var solver = CreateSolver();
        if (!solver.Available)
        {
            return;
        }

        Assert.Null(await solver.SolveAsync([], CancellationToken.None));
        Assert.Null(await solver.SolveAsync(new byte[] { 1, 2, 3, 4, 5 }, CancellationToken.None));
    }

    private static TesseractCaptchaSolver CreateSolver()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Captcha:TesseractPath"] = "tesseract",
                ["Captcha:TimeoutSeconds"] = "15"
            })
            .Build();
        return new TesseractCaptchaSolver(configuration, NullLogger<TesseractCaptchaSolver>.Instance);
    }

    private static string SamplePath(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "WapdaBill.csproj")))
        {
            dir = dir.Parent;
        }

        if (dir is null)
        {
            throw new InvalidOperationException("Could not locate the repo root (WapdaBill.csproj).");
        }

        return Path.Combine(dir.FullName, "docs", "captcha-samples", name);
    }
}
