namespace WapdaBill.Models;

/// <summary>One field on a Site Content form: the stored value being edited.</summary>
public class ContentFieldForm
{
    public string Key { get; set; } = "";

    public string Label { get; set; } = "";

    public string Value { get; set; } = "";

    public bool Multiline { get; set; }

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
