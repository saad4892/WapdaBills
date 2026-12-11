using WapdaBill.Services;

namespace WapdaBill.Models;

/// <summary>Search mode for the bill checker: 14-digit reference number or 10-digit customer ID.</summary>
public enum BillSearchType
{
    ReferenceNo,
    CustomerId
}

/// <summary>Urban / Rural code printed after the reference number.</summary>
public enum BillUrCode
{
    U,
    R
}

/// <summary>
/// Presentation model for the bill checker card (homepage + DISCO landings).
/// The POST itself still binds to <see cref="LookupForm"/> — this model only
/// carries display data, so the controller binding is untouched.
/// Field-name mapping: SearchType → hidden <c>SearchBy</c> ("refno" | "appno"),
/// UrCode → radio group <c>Ru</c> ("" | "R"), ReferenceNumber → <c>Number</c>.
/// </summary>
public sealed class BillCheckerViewModel
{
    /// <summary>The company code selected in the dropdown, if any.</summary>
    public string? Company { get; init; }

    /// <summary>Region key posted with the form (first region of the selected DISCO).</summary>
    public string Region { get; init; } = "Punjab";

    /// <summary>The DISCO the page is about (null on the homepage with no selection).</summary>
    public DiscoCompany? SelectedDisco { get; init; }

    public BillSearchType SearchType { get; init; } = BillSearchType.ReferenceNo;

    /// <summary>The number typed into the checker (reference number or customer ID).</summary>
    public string? ReferenceNumber { get; init; }

    public BillUrCode UrCode { get; init; } = BillUrCode.U;

    /// <summary>Districts / cities covered by the selected DISCO.</summary>
    public IReadOnlyList<string> CoveredCities { get; init; } = Array.Empty<string>();

    /// <summary>Other DISCOs shown in the directory grid.</summary>
    public IReadOnlyList<DiscoCompany> RelatedDiscos { get; init; } = Array.Empty<DiscoCompany>();

    /// <summary>Server-side error to show in the red alert banner, if any.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Value for the hidden <c>SearchBy</c> field the controller binds.</summary>
    public string SearchBy => SearchType == BillSearchType.CustomerId ? "appno" : "refno";

    /// <summary>Value for the <c>Ru</c> radio group the controller binds.</summary>
    public string RuValue => UrCode == BillUrCode.R ? "R" : "";

    /// <summary>Maximum digits for the current search mode (14 for reference, 10 for customer ID).</summary>
    public int MaxDigits => SearchType == BillSearchType.CustomerId ? 10 : 14;

    public static BillCheckerViewModel From(LookupForm form, DiscoCompany? disco, IEnumerable<DiscoCompany> related, string? coverage = null)
    {
        var cities = disco is null
            ? Array.Empty<string>()
            // Coverage comes from the admin-editable setting when the caller
            // passes it (DiscoCoverage); the catalog text is only the
            // fallback when no setting is supplied.
            : (coverage ?? disco.Coverage)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToArray();

        return new BillCheckerViewModel
        {
            Company = disco?.Code ?? form.Company,
            Region = form.Region,
            SelectedDisco = disco,
            SearchType = form.SearchBy == "appno" ? BillSearchType.CustomerId : BillSearchType.ReferenceNo,
            ReferenceNumber = form.Number,
            UrCode = string.Equals(form.Ru, "R", StringComparison.OrdinalIgnoreCase) ? BillUrCode.R : BillUrCode.U,
            CoveredCities = cities,
            RelatedDiscos = related.ToArray(),
            ErrorMessage = form.Error
        };
    }
}
