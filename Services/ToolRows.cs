namespace WapdaBill.Services;

/// <summary>One appliance row on the appliance calculator: watts, hours/day, quantity, monthly units.</summary>
public sealed record ApplianceRow(string Key, string Name, decimal Watts, decimal Hours, int Quantity, decimal MonthlyUnits);

/// <summary>One appliance row on the sanctioned load calculator: watts, quantity, total watts.</summary>
public sealed record LoadRow(string Key, string Name, decimal Watts, int Quantity, decimal TotalWatts);
