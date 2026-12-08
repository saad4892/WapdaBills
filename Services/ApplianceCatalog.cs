namespace WapdaBill.Services;

/// <summary>One appliance in the shared wattage table (appliance calculator + sanctioned load calculator).</summary>
public sealed record ApplianceDef(string Key, string Name, decimal DefaultWatts, decimal DefaultHours);

/// <summary>
/// Typical wattages for common Pakistani household appliances. These are the
/// shipped defaults; the live values are editable in Admin → Content
/// (group "tools.appliance", keys watts.&lt;key&gt;) and the code falls back to
/// these numbers when no stored value exists. Every wattage is user-editable
/// on the tool page itself, because models differ — the rating plate on the
/// appliance is the final answer.
/// Sources: K-Electric energy consumption calculator (via checkbillsonline.pk,
/// checked 28 Nov 2026) for fan/bulb/AC/fridge/pump figures; qaaf.com.pk
/// electricity usage calculator for hours-per-day and the remaining figures;
/// pakistanpost.pk, mastoorgroup.com and luminey.com agree on the same
/// ranges (ceiling fan 75–80 W, 1.5-ton inverter AC 1,000–1,600 W,
/// non-inverter 1,800–2,000 W, 1 HP pump 750 W, iron 1,000 W, geyser 2,000 W).
/// Where sources disagreed the K-Electric figure was used (pedestal fan 90 W,
/// LED bulb 10 W, inverter AC 1 ton 900 W / 1.5 ton 1,200 W).
/// </summary>
public static class ApplianceCatalog
{
    public static readonly IReadOnlyList<ApplianceDef> Items =
    [
        new("ceiling-fan", "Ceiling fan", 80, 12),
        new("dc-fan", "Ceiling fan (DC inverter)", 35, 12),
        new("pedestal-fan", "Pedestal fan", 90, 8),
        new("led-bulb", "LED bulb", 10, 6),
        new("led-tube", "LED tube light", 18, 6),
        new("energy-saver", "Energy saver (CFL)", 15, 6),
        new("refrigerator", "Refrigerator", 150, 10),
        new("deep-freezer", "Deep freezer", 200, 12),
        new("ac-inverter-1ton", "Inverter AC (1 ton)", 900, 8),
        new("ac-inverter-1-5ton", "Inverter AC (1.5 ton)", 1200, 8),
        new("ac-noninverter-1-5ton", "Non-inverter AC (1.5 ton)", 1800, 8),
        new("air-cooler", "Air cooler", 150, 10),
        new("led-tv", "LED TV", 80, 5),
        new("washing-machine", "Washing machine", 500, 1),
        new("water-pump", "Water pump (1 HP)", 750, 1),
        new("iron", "Electric iron", 1000, 0.5m),
        new("geyser", "Electric geyser", 2000, 2),
    ];
}
