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
/// Primary source: K-Electric energy consumption calculator (via
/// checkbillsonline.pk, checked 28 Nov 2026), corroborated by qaaf.com.pk,
/// pakistanpost.pk, mastoorgroup.com and luminey.com. Defaults follow KE
/// except where KE's own figure is flagged as suspect: deep freezer kept at
/// 200 W (KE 150 W looks low against 200–300 W elsewhere) and washing
/// machine kept at 500 W (KE 900 W is an automatic/heater model; most homes
/// use a twin-tub at 400–500 W). Refrigerator uses KE 180 W with 8 effective
/// hours (compressor cycles) — about 43 units a month, matching qaaf's 45.
/// KE figures are rated/max watts, so fridge/AC hours are effective running
/// hours, not hours switched on. UPS charger has no published typical
/// figure and is not listed.
/// </summary>
public static class ApplianceCatalog
{
    public static readonly IReadOnlyList<ApplianceDef> Items =
    [
        new("ceiling-fan", "Ceiling fan", 80, 12),
        new("dc-fan", "Ceiling fan (DC inverter)", 30, 12),
        new("pedestal-fan", "Pedestal fan", 90, 8),
        new("led-bulb", "LED bulb", 10, 6),
        new("led-tube", "LED tube light", 18, 6),
        new("energy-saver", "Energy saver (CFL)", 15, 6),
        new("refrigerator", "Refrigerator", 180, 8),
        new("deep-freezer", "Deep freezer", 200, 12),
        new("ac-inverter-1ton", "Inverter AC (1 ton)", 900, 8),
        new("ac-inverter-1-5ton", "Inverter AC (1.5 ton)", 1200, 8),
        new("ac-noninverter-1-5ton", "Non-inverter AC (1.5 ton)", 2000, 8),
        new("air-cooler", "Air cooler", 150, 10),
        new("led-tv", "LED TV", 60, 5),
        new("washing-machine", "Washing machine", 500, 1),
        new("water-pump", "Water pump (1 HP)", 750, 1),
        new("iron", "Electric iron", 1020, 0.5m),
        new("geyser", "Electric geyser", 2000, 2),
    ];
}
