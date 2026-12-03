namespace WapdaBill.Models;

/// <summary>
/// One editable piece of site copy. Grouped key-value rows: the group is the
/// admin screen the string is edited on, the key identifies the string inside
/// that group. The code defaults in <see cref="Services.ContentDefaults"/> are
/// the seed values; a missing row means "use the shipped text".
/// </summary>
public class ContentSetting
{
    public int Id { get; set; }

    public string Group { get; set; } = "";

    public string Key { get; set; } = "";

    public string Value { get; set; } = "";

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
