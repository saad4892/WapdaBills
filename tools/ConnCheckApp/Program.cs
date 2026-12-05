using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

var config = new ConfigurationBuilder()
    .SetBasePath(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..","..","..","..")))
    .AddJsonFile("appsettings.json", optional: true)
    .AddUserSecrets("wapdabill-cms-sqlserver-2026")
    .AddEnvironmentVariables()
    .Build();

var cs = config.GetConnectionString("Default");
if (string.IsNullOrWhiteSpace(cs) || cs.Contains("SET_VIA_USER_SECRETS", StringComparison.Ordinal))
{
    // user-secrets should override; if still placeholder, fail clearly
    Console.WriteLine("RESULT:NO_SECRET");
    return;
}

var b = new SqlConnectionStringBuilder(cs) { ConnectTimeout = 15 };
Console.WriteLine("TARGET:" + b.DataSource + "/" + b.InitialCatalog + " user=" + b.UserID);
try
{
    await using var c = new SqlConnection(b.ConnectionString);
    await c.OpenAsync();
    Console.WriteLine("RESULT:SQL_OK");
    await using var cmd = c.CreateCommand();
    cmd.CommandText = @"
SELECT
 (SELECT COUNT(*) FROM wapdabill.Discos) AS Discos,
 (SELECT COUNT(*) FROM wapdabill.ContentPages) AS Pages,
 (SELECT COUNT(*) FROM wapdabill.AdminUsers) AS Admins,
 (SELECT COUNT(*) FROM wapdabill.BlogPosts) AS Guides";
    await using var r = await cmd.ExecuteReaderAsync();
    if (await r.ReadAsync())
        Console.WriteLine($"COUNTS:discos={r.GetInt32(0)};pages={r.GetInt32(1)};admins={r.GetInt32(2)};guides={r.GetInt32(3)}");
}
catch (Exception ex)
{
    Console.WriteLine("RESULT:SQL_FAIL");
    Console.WriteLine("ERROR:" + ex.GetType().Name + ": " + ex.Message);
}

