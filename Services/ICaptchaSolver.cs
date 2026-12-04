namespace WapdaBill.Services;

/// <summary>
/// Reads the text of a CAPTCHA image. Implementations are best-effort:
/// <see cref="SolveAsync"/> returns null when the text could not be read,
/// and the caller retries with a fresh image.
/// </summary>
public interface ICaptchaSolver
{
    /// <summary>True when the solver backend is usable (for example the tesseract binary exists).</summary>
    bool Available { get; }

    /// <summary>Reads the code from raw image bytes (PNG). Returns null when it could not be read.</summary>
    Task<string?> SolveAsync(byte[] imageBytes, CancellationToken cancellationToken);
}
