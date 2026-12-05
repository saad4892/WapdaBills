# Starts PitcRelay on this Pakistan laptop (port 5088).
# Keep this window open while the live site needs bill data.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$envFile = Join-Path $root "relay.local.env"
if (-not (Test-Path $envFile)) {
    throw "Missing relay.local.env — generate ApiKey first."
}

Get-Content $envFile | ForEach-Object {
    $line = $_.Trim()
    if ($line -and -not $line.StartsWith("#") -and $line.Contains("=")) {
        $i = $line.IndexOf("=")
        $name = $line.Substring(0, $i)
        $value = $line.Substring($i + 1)
        Set-Item -Path "Env:$name" -Value $value
    }
}

Write-Host "PitcRelay starting on $($env:ASPNETCORE_URLS)" -ForegroundColor Cyan
Write-Host "Health: $($env:ASPNETCORE_URLS)/health" -ForegroundColor DarkGray
Write-Host "PITC probe: $($env:ASPNETCORE_URLS)/health/pitc" -ForegroundColor DarkGray

Set-Location $root
dotnet run -c Release --no-launch-profile
