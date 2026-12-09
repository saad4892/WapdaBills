namespace WapdaBill.Models;

/// <summary>
/// Full bill fields parsed from the official PITC bill document — the same
/// document shown in the result-page iframe. Every field is optional: a field
/// the document does not carry stays null and is simply left out of the PDF.
/// Nothing here is ever invented or estimated.
/// </summary>
public sealed class BillDetail
{
    public string? Feeder { get; set; }
    public string? SubDivision { get; set; }
    public string? Category { get; set; }
    public string? TariffCategory { get; set; }
    public string? SanLoad { get; set; }
    public string? Tariff { get; set; }
    public string? ConnectionDate { get; set; }
    public string? MeterNo { get; set; }
    public string? MF { get; set; }
    public string? PreviousReading { get; set; }
    public string? PresentReading { get; set; }
    public string? TotalElectricityCharges { get; set; }
    public string? Subsidies { get; set; }
    public string? NetElectricityCharges { get; set; }
    public string? Taxes { get; set; }
    public string? CurrentBill { get; set; }
    public string? Arrears { get; set; }
    public string? Installment { get; set; }
    public string? Adjustments { get; set; }
    public string? WECredit { get; set; }
    public string? LockOpenCredit { get; set; }
    public string? TotalFPA { get; set; }
    public string? GrandTotal { get; set; }
    public string? ReadingDate { get; set; }
    public string? IssueDate { get; set; }
    public string? PayableAfterTill30 { get; set; }
    public string? PayableAfter30Plus { get; set; }
    public string? SurchargeTill30 { get; set; }
    public string? SurchargeAfter30 { get; set; }
    public string? AmountPaid { get; set; }
    public string? PaymentDate { get; set; }
    public List<BillHistoryRow> History { get; set; } = new();
}

public sealed class BillHistoryRow
{
    public string Month { get; set; } = "";
    public string Status { get; set; } = "";
    public string Units { get; set; } = "";
    public string Bill { get; set; } = "";
    public string Payment { get; set; } = "";
}
