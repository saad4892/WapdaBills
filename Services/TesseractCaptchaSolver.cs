using System.Diagnostics;

namespace WapdaBill.Services;

/// <summary>
/// Solves PITC's CAPTCHA images (4-digit or legacy 6-character) with the free Tesseract OCR engine.
/// Shells out to the <c>tesseract</c> CLI (image bytes on stdin, text on stdout).
/// No paid service, no API keys.
///
/// How it reads the code (measured on real PITC samples — see
/// docs/captcha-samples/; raw whole-image tesseract only gets ~0-1 of 5):
///   1. Threshold at 100. The crossing lines and noise dots are mid-grey while
///      the characters are near-black, so the lines mostly vanish and clean
///      character cores remain.
///   2. Connected components + merging re-joins characters a line split apart.
///   3. Each character is OCR'd on its own (4x bilinear upscale,
///      binarized at 140), primary config first (pad 3, psm 8 — read 5/5
///      samples exactly); the other configs are fallbacks when it fails.
///   4. If segmentation fails, fall back to whole-image OCR on the
///      thresholded, upscaled image, then to the raw image bytes.
/// PITC codes are now 4 digits (verified live 2026-12-21: form maxlength=4;
/// previously 6 A-Z0-9). Both are supported (Saad 2026-12-21): segmentation
/// count auto-detects the length — 4 reads digits-only, 6 reads A-Z0-9.
/// Anything else is unreadable and the caller retries
/// with a fresh image.
///
/// NOTE: this file pairs with CaptchaImage.cs in this folder. An earlier
/// parallel attempt replaced the repo's solver with a different design
/// (CaptchaSolution + PngBorder, raw whole-image reads + agreement voting,
/// measured ~4/7 per attempt); the segmented version here is the one that
/// proved the real bill fetch end to end, so it is the implementation kept.
/// </summary>
public sealed class TesseractCaptchaSolver : ICaptchaSolver
{
    private const string DigitWhitelist = "0123456789";
    private const string AlphaNumericWhitelist = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private static bool IsExpectedLength(int length) => length is 4 or 6;
    private static string WhitelistFor(int length) => length == 4 ? DigitWhitelist : AlphaNumericWhitelist;
    private static bool IsValidCode(string code) =>
        (code.Length == 4 && code.All(char.IsDigit)) ||
        (code.Length == 6 && code.All(c => char.IsDigit(c) || c is >= 'A' and <= 'Z'));

    // Segmentation constants, tuned on the real samples.
    private const byte SegmentThreshold = 100;
    private const byte CropThreshold = 140;
    private const int Upscale = 4;
    private const int MinComponentArea = 8;

    // Segment configs: (crop padding in px, tesseract page-segmentation mode).
    // Run in order, first valid-length result wins (see SolveSegmentedAsync).
    private static readonly (int Pad, int Psm)[] SegmentConfigs = { (3, 8), (2, 8), (3, 10) };

    private readonly ILogger<TesseractCaptchaSolver> _logger;
    private readonly string _tesseractPath;
    private readonly int _timeoutSeconds;
    private bool _available;
    private bool _missingLogged;

    public TesseractCaptchaSolver(IConfiguration configuration, ILogger<TesseractCaptchaSolver> logger)
    {
        _logger = logger;
        _tesseractPath = configuration["Captcha:TesseractPath"] ?? "tesseract";
        _timeoutSeconds = configuration.GetValue("Captcha:TimeoutSeconds", 15);
        if (_timeoutSeconds < 5)
        {
            _timeoutSeconds = 5;
        }

        _available = IsExecutableAvailable(_tesseractPath);
        if (!_available)
        {
            _logger.LogWarning(
                "Tesseract binary '{Path}' was not found. CAPTCHA solving is disabled; install tesseract-ocr or set Captcha:TesseractPath.",
                _tesseractPath);
        }
    }

    public bool Available => _available;

    public async Task<string?> SolveAsync(byte[] imageBytes, CancellationToken cancellationToken)
    {
        if (!_available || imageBytes.Length == 0)
        {
            return null;
        }

        var image = CaptchaImage.DecodePng(imageBytes);
        if (image is not null)
        {
            var voted = await SolveSegmentedAsync(image, cancellationToken);
            if (voted is not null)
            {
                return voted;
            }

            var whole = await SolveWholeImageAsync(image, cancellationToken);
            if (whole is not null)
            {
                return whole;
            }
        }

        // Last resort: the raw image straight to tesseract.
        var rawDigits = await RunTesseractAsync(imageBytes, 8, cancellationToken, DigitWhitelist);
        if (IsValidCode(rawDigits) && rawDigits.Length == 4) return rawDigits;
        var rawAlpha = await RunTesseractAsync(imageBytes, 8, cancellationToken, AlphaNumericWhitelist);
        return IsValidCode(rawAlpha) ? rawAlpha : null;
    }

    private async Task<string?> SolveSegmentedAsync(CaptchaImage image, CancellationToken cancellationToken)
    {
        var binary = image.Threshold(SegmentThreshold);
        var components = CaptchaImage.FindComponents(binary)
            .Where(c => c.Area >= MinComponentArea)
            .ToList();
        var merged = CaptchaImage.MergeComponents(components);
        if (!IsExpectedLength(merged.Count))
        {
            // A crossing line can split one character into pieces far apart;
            // retry the merge with wider gaps before giving up (also exact on
            // the fresh samples this was measured on).
            merged = CaptchaImage.MergeComponents(components, xGap: 8, yGap: 4);
        }

        if (!IsExpectedLength(merged.Count))
        {
            _logger.LogDebug("Segmentation found {Count} characters (expected 4 or 6).", merged.Count);
            return null;
        }

        // Run the segment configs SEQUENTIALLY, primary first: on this VM's
        // shared CPU concurrent tesseract processes starve each other into
        // 15s timeouts (one live solve took 78s). The primary config alone
        // read 5/5 samples exactly, so its valid result is returned
        // immediately; the others are fallbacks for when it fails.
        foreach (var config in SegmentConfigs)
        {
            var result = await SolveAllCharactersAsync(image, merged, config.Pad, config.Psm, cancellationToken);
            if (result is not null && IsValidCode(result) && result.Length == merged.Count)
            {
                _logger.LogDebug("Segmented solve: config (pad {Pad}, psm {Psm}) -> '{Code}'", config.Pad, config.Psm, result);
                return result;
            }
        }

        return null;
    }

    private async Task<string?> SolveAllCharactersAsync(
        CaptchaImage image, List<CaptchaImage.Component> components, int pad, int psm, CancellationToken cancellationToken)
    {
        var chars = new char[components.Count];
        for (var i = 0; i < components.Count; i++)
        {
            var component = components[i];
            var crop = image
                .Crop(component.MinX - pad, component.MinY - pad, component.Width + pad * 2, component.Height + pad * 2)
                .ResizeBilinear(
                    Math.Max(1, (component.Width + pad * 2) * Upscale),
                    Math.Max(1, (component.Height + pad * 2) * Upscale))
                .Binarize(CropThreshold);
            var output = await RunTesseractAsync(crop.EncodePng(), psm, cancellationToken, WhitelistFor(components.Count));
            if (output.Length == 0)
            {
                return null;
            }

            chars[i] = output[0];
        }

        return new string(chars);
    }

    private async Task<string?> SolveWholeImageAsync(CaptchaImage image, CancellationToken cancellationToken)
    {
        var processed = image
            .Binarize(SegmentThreshold)
            .ResizeBilinear(image.Width * 3, image.Height * 3);
        var digits = await RunTesseractAsync(processed.EncodePng(), 6, cancellationToken, DigitWhitelist);
        if (digits.Length == 4 && IsValidCode(digits)) return digits;
        var alpha = await RunTesseractAsync(processed.EncodePng(), 6, cancellationToken, AlphaNumericWhitelist);
        return IsValidCode(alpha) ? alpha : null;
    }

    /// <summary>
    /// Runs tesseract once and returns the cleaned output (whitelist characters
    /// only, uppercased). Empty string means the run failed or read nothing.
    /// </summary>
    private async Task<string> RunTesseractAsync(byte[] pngBytes, int psm, CancellationToken cancellationToken, string whitelist)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _tesseractPath,
            Arguments = $"stdin stdout --psm {psm} -c tessedit_char_whitelist=" + whitelist,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            _available = false;
            if (!_missingLogged)
            {
                _missingLogged = true;
                _logger.LogError(ex, "Could not start tesseract '{Path}'. CAPTCHA solving is disabled.", _tesseractPath);
            }

            return string.Empty;
        }

        if (process is null)
        {
            _logger.LogWarning("Tesseract did not start.");
            return string.Empty;
        }

        using var _ = process;
        try
        {
            await process.StandardInput.BaseStream.WriteAsync(pngBytes, cancellationToken);
            process.StandardInput.Close();

            // Start draining stdout/stderr before waiting, so a full pipe can never block the process.
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(_timeoutSeconds));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            await process.WaitForExitAsync(linked.Token);

            var output = await stdoutTask;
            await stderrTask;
            return new string(output.Where(c => whitelist.Contains(c)).ToArray());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Tesseract timed out after {Timeout}s.", _timeoutSeconds);
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not kill timed-out tesseract process.");
            }

            return string.Empty;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Tesseract failed.");
            return string.Empty;
        }
    }

    private static bool IsExecutableAvailable(string path)
    {
        if (path.Contains(Path.DirectorySeparatorChar) || path.Contains(Path.AltDirectorySeparatorChar))
        {
            return File.Exists(path);
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        return pathEnv
            .Split(Path.PathSeparator)
            .Where(dir => !string.IsNullOrWhiteSpace(dir))
            .Any(dir => File.Exists(Path.Combine(dir, path)));
    }
}
