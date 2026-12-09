using PdfSharpCore.Fonts;

namespace WapdaBill.Services;

/// <summary>
/// Pins the PDF font to Liberation Sans (SIL OFL, free to redistribute),
/// metrically identical to Arial/Helvetica. Without this, PdfSharpCore's
/// default resolver falls back to whatever system font it finds first —
/// on this dev VM that was a Telugu font, so every Latin letter in the PDF
/// rendered as a box. With this resolver the PDF embeds a proper Latin font
/// on every machine, dev or live, and no longer depends on system fonts.
/// </summary>
public sealed class PdfFontResolver : IFontResolver
{
    private readonly string _fontsDir;
    private byte[]? _regular;
    private byte[]? _bold;

    public PdfFontResolver(string fontsDir) => _fontsDir = fontsDir;

    public string DefaultFontName => "LiberationSans";

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        // The PDF only ever asks for Helvetica regular/bold; both map to
        // Liberation Sans. Italics are not used — fall back to the upright face.
        return new FontResolverInfo(isBold ? "LiberationSans-Bold" : "LiberationSans", isBold, isItalic);
    }

    public byte[] GetFont(string faceName)
    {
        if (faceName == "LiberationSans-Bold")
        {
            _bold ??= File.ReadAllBytes(Path.Combine(_fontsDir, "LiberationSans-Bold.ttf"));
            return _bold;
        }

        _regular ??= File.ReadAllBytes(Path.Combine(_fontsDir, "LiberationSans-Regular.ttf"));
        return _regular;
    }
}
