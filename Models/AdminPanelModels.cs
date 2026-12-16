namespace WapdaBill.Models;

/// <summary>One uploaded image file on the server (Admin → Media).
/// The file lives under wwwroot/uploads (older uploads: wwwroot/media);
/// the database only ever stores its URL.</summary>
public sealed record MediaFileItem(string Url, string Name, long Size, DateTime ModifiedUtc, bool IsLegacy);
