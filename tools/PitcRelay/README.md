# PitcRelay (Pakistan outbound hop)

MonsterASP (and most foreign hosts) cannot reach `bill.pitc.com.pk`. This small API runs on a **Pakistan IP** (VPS or laptop) and fetches PITC on behalf of the main site.

**Laptop (free):** see [LAPTOP_SETUP.md](LAPTOP_SETUP.md) — `Start-Relay.ps1` + `Start-Tunnel.ps1` (ngrok).

## Before deploy

On the VPS, prove PITC is reachable:

```bash
curl -I https://bill.pitc.com.pk/mepcobill
# expect HTTP 200
```

If that times out, the VPS IP is not usable for PITC — pick another Pakistan host.

## Configure

```bash
export Relay__ApiKey="$(openssl rand -hex 32)"
export ASPNETCORE_URLS=http://0.0.0.0:5088
dotnet run -c Release --project tools/PitcRelay
```

Put the same key on the main site:

```json
"PitcRelay": {
  "BaseUrl": "https://YOUR-PK-RELAY.example.com",
  "ApiKey": "<same key>"
}
```

Or env on MonsterASP: `PitcRelay__BaseUrl`, `PitcRelay__ApiKey`.

## Endpoints

| Method | Path | Auth | Purpose |
|--------|------|------|---------|
| GET | `/health` | no | liveness |
| GET | `/health/pitc` | no | proves this host can open PITC |
| POST | `/v1/bill` | `X-Api-Key` | fetch bill HTML |
| POST | `/v1/snaps` | `X-Api-Key` | snaps JSON proxy |

## Security

- Use HTTPS in front (Caddy/nginx).
- Long random `ApiKey`; never commit the real key.
- Do not expose without the key — it is a paid/abusible PITC front.
