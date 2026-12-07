namespace WapdaBill.Services;

/// <summary>
/// Residential electricity tariff figures for the calculator and the
/// per-unit tariff page.
///
/// Source: NEPRA's uniform-tariff decision of 11 Feb 2026, notified by the
/// Ministry of Energy as S.R.O. 279(I)/2026 (12 Feb 2026). The rates below
/// are the "GoP applicable" column — what consumers actually pay after the
/// government's cross-subsidy. NEPRA's higher "uniform determined" column
/// (e.g. Rs 37.99 for 301–400 units) is the cost-based figure before subsidy
/// and is NOT used here. Last checked 7 Dec 2026.
///
/// Deliberately NOT included: fuel price adjustment (FCA) and quarterly
/// tariff adjustment (QTA) — both change every month — and the FC surcharge.
/// The calculator shows the base estimate only and says so on the page.
/// </summary>
public static class TariffRates
{
    public const string Source = "S.R.O. 279(I)/2026 (Ministry of Energy, 12 Feb 2026) — NEPRA uniform tariff decision, 11 Feb 2026";
    public const string LastChecked = "7 Dec 2026";

    public sealed record SlabRow(string Category, string Units, decimal Rate, decimal FixedPerKw);

    /// <summary>All residential slabs, domestic connections under 5 kW.</summary>
    public static readonly IReadOnlyList<SlabRow> Table = new[]
    {
        new SlabRow("Lifeline", "Up to 50", 3.95m, 0m),
        new SlabRow("Lifeline", "51 – 100", 7.74m, 0m),
        new SlabRow("Protected", "1 – 100", 10.54m, 200m),
        new SlabRow("Protected", "101 – 200", 13.01m, 300m),
        new SlabRow("Unprotected", "1 – 100", 22.44m, 275m),
        new SlabRow("Unprotected", "101 – 200", 28.91m, 300m),
        new SlabRow("Unprotected", "201 – 300", 33.10m, 350m),
        new SlabRow("Unprotected", "301 – 400", 36.46m, 400m),
        new SlabRow("Unprotected", "401 – 500", 38.95m, 500m),
        new SlabRow("Unprotected", "501 – 600", 40.22m, 675m),
        new SlabRow("Unprotected", "601 – 700", 41.85m, 675m),
        new SlabRow("Unprotected", "Above 700", 47.20m, 675m),
    };

    public sealed record EstimateResult(
        string CategoryLabel,
        string SlabLabel,
        decimal Rate,
        decimal EnergyCharge,
        decimal FixedCharge,
        decimal Total,
        string Note);

    /// <summary>
    /// Base estimate (energy charge + fixed charge) before FCA, QTA,
    /// surcharges and taxes. Returns null + an error message when the
    /// category does not apply to the units entered.
    /// Unprotected pays ONE rate on ALL units (the slab the total falls in).
    /// Protected and Lifeline are progressive within their bands.
    /// </summary>
    public static (EstimateResult? Result, string? Error) Estimate(int units, string category, decimal loadKw)
    {
        if (units < 1 || units > 5000)
        {
            return (null, "Enter units between 1 and 5000.");
        }

        if (loadKw < 0 || loadKw > 50)
        {
            return (null, "Sanctioned load must be between 0 and 50 kW.");
        }

        switch (category)
        {
            case "lifeline":
            {
                if (units > 100)
                {
                    return (null, "Lifeline rates apply only up to 100 units a month. For more than 100 units choose Protected or Unprotected.");
                }

                var first = Math.Min(units, 50);
                var rest = units - first;
                var energy = first * 3.95m + rest * 7.74m;
                return (new EstimateResult(
                    "Lifeline", units <= 50 ? "Up to 50 units" : "51 – 100 units", units <= 50 ? 3.95m : 7.74m,
                    energy, 0m, energy,
                    "Lifeline is for the lowest-use domestic connections. No fixed charge."), null);
            }

            case "protected":
            {
                if (units > 200)
                {
                    return (null, "Protected rates apply only when you used 200 units or less in each of the last 6 months. Using 201 units in any one month makes that bill unprotected — choose Unprotected.");
                }

                var first = Math.Min(units, 100);
                var rest = units - first;
                var energy = first * 10.54m + rest * 13.01m;
                var fixedPerKw = units <= 100 ? 200m : 300m;
                var fixedCharge = fixedPerKw * loadKw;
                return (new EstimateResult(
                    "Protected", units <= 100 ? "1 – 100 units" : "101 – 200 units", units <= 100 ? 10.54m : 13.01m,
                    energy, fixedCharge, energy + fixedCharge,
                    "Protected means you used 200 units or less in each of the last 6 months. Fixed charge is per kW of sanctioned load."), null);
            }

            case "unprotected":
            {
                var (rate, fixedPerKw, label) = units switch
                {
                    <= 100 => (22.44m, 275m, "1 – 100 units"),
                    <= 200 => (28.91m, 300m, "101 – 200 units"),
                    <= 300 => (33.10m, 350m, "201 – 300 units"),
                    <= 400 => (36.46m, 400m, "301 – 400 units"),
                    <= 500 => (38.95m, 500m, "401 – 500 units"),
                    <= 600 => (40.22m, 675m, "501 – 600 units"),
                    <= 700 => (41.85m, 675m, "601 – 700 units"),
                    _ => (47.20m, 675m, "Above 700 units"),
                };
                var energy = units * rate;
                var fixedCharge = fixedPerKw * loadKw;
                return (new EstimateResult(
                    "Unprotected", label, rate,
                    energy, fixedCharge, energy + fixedCharge,
                    "Unprotected pays one rate on all units — the slab the month's total falls in. Fixed charge is per kW of sanctioned load."), null);
            }

            default:
                return (null, "Choose a category: Lifeline, Protected or Unprotected.");
        }
    }

    public sealed record PeakWindow(string Season, string ExWapda, string Karachi);

    /// <summary>
    /// Time-of-use peak windows. Ex-WAPDA DISCOs (LESCO, MEPCO, FESCO, IESCO,
    /// GEPCO, PESCO, HESCO, SEPCO, QESCO, TESCO) share one seasonal table from
    /// NEPRA's schedule of tariff; K-Electric publishes its own two-season
    /// table. Peak is always a 4-hour evening window; the other 20 hours are
    /// off-peak. Last checked 7 Dec 2026.
    /// </summary>
    public static readonly IReadOnlyList<PeakWindow> PeakWindows = new[]
    {
        new PeakWindow("December – February", "5:00 PM – 9:00 PM", "6:00 PM – 10:00 PM"),
        new PeakWindow("March – May", "6:00 PM – 10:00 PM", "6:00 PM – 10:00 PM (March); 6:30 PM – 10:30 PM (April – May)"),
        new PeakWindow("June – August", "7:00 PM – 11:00 PM", "6:30 PM – 10:30 PM"),
        new PeakWindow("September – November", "6:00 PM – 10:00 PM", "6:30 PM – 10:30 PM (Sep – Oct); 6:00 PM – 10:00 PM (Nov)"),
    };

    /// <summary>Residential time-of-use energy rates, Rs per unit (S.R.O. 279(I)/2026).</summary>
    public const decimal TouPeakExWapda = 46.85m;
    public const decimal TouOffPeakExWapda = 34.53m;
    public const decimal TouPeakKarachi = 46.85m;
    public const decimal TouOffPeakKarachi = 40.53m;

    /// <summary>TOU fixed charge, Rs per kW per month (connections 5 kW and above).</summary>
    public const decimal TouFixedPerKw = 675m;
}
