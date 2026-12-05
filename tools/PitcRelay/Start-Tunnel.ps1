# Exposes local PitcRelay (5088) with ngrok. Keep open with Start-Relay.ps1.
# Writes public URL to tunnel.url.txt and LIVE_ENV.txt for MonsterASP.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$envFile = Join-Path $root "relay.local.env"
if (-not (Test-Path $envFile)) {
    throw "Missing relay.local.env"
}

$apiKey = (Get-Content $envFile | Where-Object { $_ -like "Relay__ApiKey=*" }) -replace "^Relay__ApiKey=", ""
if ([string]::IsNullOrWhiteSpace($apiKey) -or $apiKey.Length -lt 24) {
    throw "Relay__ApiKey missing or too short in relay.local.env"
}

function Get-NgrokHttpsUrl {
    try {
        $tunnels = Invoke-RestMethod -Uri "http://127.0.0.1:4040/api/tunnels" -TimeoutSec 2
        $https = $tunnels.tunnels | Where-Object { $_.public_url -like "https://*" } | Select-Object -First 1
        if ($https) { return $https.public_url.TrimEnd("/") }
    } catch { }
    return $null
}

Write-Host "Waiting for local relay on 127.0.0.1:5088 ..." -ForegroundColor Yellow
$ok = $false
for ($i = 0; $i -lt 30; $i++) {
    try {
        $null = Invoke-WebRequest -Uri "http://127.0.0.1:5088/health" -UseBasicParsing -TimeoutSec 2
        $ok = $true
        break
    } catch {
        Start-Sleep -Seconds 1
    }
}
if (-not $ok) {
    throw "Relay not reachable. Run Start-Relay.ps1 first in another terminal."
}

$publicUrl = Get-NgrokHttpsUrl
if (-not $publicUrl) {
    Write-Host "Starting ngrok http 5088 ..." -ForegroundColor Cyan
    # Windows Store ngrok wrapper PID dies quickly; track by process name + API instead.
    Start-Process -FilePath "ngrok" -ArgumentList @("http", "5088") -WindowStyle Normal | Out-Null

    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Seconds 1
        $publicUrl = Get-NgrokHttpsUrl
        if ($publicUrl) { break }
    }
}

if (-not $publicUrl) {
    Get-Process -Name ngrok -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    throw "ngrok did not publish a URL. Run 'ngrok config add-authtoken YOUR_TOKEN' once (free account at ngrok.com)."
}

Set-Content -Path (Join-Path $root "tunnel.url.txt") -Value $publicUrl -Encoding ASCII

$live = @"
# Paste these into MonsterASP → Environment / Configuration, then restart the site.
PitcRelay__BaseUrl=$publicUrl
PitcRelay__ApiKey=$apiKey

# After set, test:
# 1) Keep Start-Relay.ps1 + this tunnel running on the laptop
# 2) Open https://electricitybills.runasp.net and check a MEPCO bill
# 3) Laptop must stay awake (power settings: never sleep while plugged in)
"@
Set-Content -Path (Join-Path $root "LIVE_ENV.txt") -Value $live -Encoding ASCII

Write-Host ""
Write-Host "Tunnel OK: $publicUrl" -ForegroundColor Green
Write-Host "Wrote: tunnel.url.txt and LIVE_ENV.txt" -ForegroundColor Green
Write-Host "Copy PitcRelay__* values from LIVE_ENV.txt into MonsterASP panel." -ForegroundColor Yellow
Write-Host "Leave this window open. Ctrl+C stops waiting (ngrok may keep running until you close its window)." -ForegroundColor DarkGray
Write-Host ""

try {
    while ($true) {
        $still = Get-Process -Name ngrok -ErrorAction SilentlyContinue
        $urlNow = Get-NgrokHttpsUrl
        if (-not $still -or -not $urlNow) {
            Write-Host "ngrok stopped." -ForegroundColor Red
            break
        }
        Start-Sleep -Seconds 5
    }
} finally {
    Get-Process -Name ngrok -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}
