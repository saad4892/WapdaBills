# Laptop relay (free jugaad)

Live site (MonsterASP) cannot reach PITC. This laptop (Pakistan IP) runs `PitcRelay`; ngrok gives it a public HTTPS URL.

## One-time

1. Free ngrok account → https://dashboard.ngrok.com/get-started/your-authtoken  
2. In PowerShell:

```powershell
ngrok config add-authtoken YOUR_TOKEN_HERE
```

3. `relay.local.env` already has `Relay__ApiKey` (do not commit).

## Every time bills should work on live

**Terminal 1**

```powershell
cd F:\WapdaBills\WapdaBills\tools\PitcRelay
.\Start-Relay.ps1
```

**Terminal 2**

```powershell
cd F:\WapdaBills\WapdaBills\tools\PitcRelay
.\Start-Tunnel.ps1
```

Copy from `LIVE_ENV.txt` into MonsterASP environment:

- `PitcRelay__BaseUrl`
- `PitcRelay__ApiKey`

Restart the live app once after setting env.  
If ngrok free URL changes on restart, update `PitcRelay__BaseUrl` again.

## Checks

- Local: http://127.0.0.1:5088/health/pitc → `reachedHost: true`
- Tunnel: `https://YOUR.ngrok-free.app/health`
- Live bill form should then load data

## Power

Windows: Settings → System → Power → Screen and sleep → **Never** while plugged in.
