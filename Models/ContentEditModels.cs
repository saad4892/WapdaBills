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

    /// <summary>Body/Article field: render the rich text editor, not a plain textarea.</summary>
    public bool RichText { get; set; }

    /// <summary>One-line plain-English help for the data-entry team.</summary>
    public string? HelpText { get; set; }

    /// <summary>Character-counter guide length (60 title / 150 description), if any.</summary>
    public int? CharLimit { get; set; }
}

/// <summary>One Site Content admin screen: a group of fields posted together.</summary>
public class ContentGroupForm
{
    public string Group { get; set; } = "";

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public List<ContentFieldForm> Fields { get; set; } = [];

    /// <summary>Note about fields that moved to their one canonical place
    /// (Admin → Pages), shown at the top of the form. HTML.</summary>
    public string? MovedNote { get; set; }

    /// <summary>Front-end page this group mostly controls (preview link).</summary>
    public string PreviewUrl { get; set; } = "/";

    /// <summary>Undo snapshot of the last save in this group, when one exists.</summary>
    public Services.UndoSnapshot? Undo { get; set; }
}

/// <summary>One tool on the Admin → Tools screen: its card image + alt text.</summary>
public sealed record ToolImageItem(string Slug, string Title, string Href, string ImageUrl, string AltText);

/// <summary>Hero section image + its alt text (Admin → Pages).</summary>
public sealed record HeroImageModel(string? Src, string? Alt);
