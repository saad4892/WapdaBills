namespace WapdaBill.Models;

/// <summary>One field on a Site Content form: the stored value being edited.</summary>
public class ContentFieldForm
{
    public string Key { get; set; } = "";

    public string Label { get; set; } = "";

    /// <summary>The stored value being edited. Nullable so the model binder
    /// does not treat an empty value as a validation error — whether an
    /// empty value is allowed is decided by <see cref="Optional"/> in the
    /// admin POST action, not by the binder. The POST action normalises
    /// null to "" before saving.</summary>
    public string? Value { get; set; } = "";

    public bool Multiline { get; set; }

    /// <summary>Textarea height for multiline fields (default 3).</summary>
    public int Rows { get; set; } = 3;

    /// <summary>When true the field may be left blank (e.g. a Body/Article field).</summary>
    public bool Optional { get; set; }

    public string? Hint { get; set; }
}

/// <summary>One Site Content admin screen: a group of fields posted together.</summary>
public class ContentGroupForm
{
    public string Group { get; set; } = "";

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public List<ContentFieldForm> Fields { get; set; } = [];
}

/// <summary>One tool on the Admin → Tools screen: its card image.</summary>
public sealed record ToolImageItem(string Slug, string Title, string Href, string ImageUrl);
