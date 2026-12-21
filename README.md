# Apna Bills (apnabills.pk)

## Bill lookup (PITC) and the CAPTCHA

Bill lookup fetches live bills from the PITC portal (`bill.pitc.com.pk`).
PITC shows a 6-character image CAPTCHA on every DISCO form, so the lookup
solves it with the **free Tesseract OCR engine** — no paid service, no API
keys. The solver segments the image into its 6 characters and reads each one
(`Services/TesseractCaptchaSolver.cs` + `Services/CaptchaImage.cs`); a lookup
retries up to 3 times with a fresh CAPTCHA, and if the code still cannot be
read the site says so honestly instead of claiming the number was not found.

### Server requirement (VPS / any deployment)

Tesseract must be installed where the app runs, or every bill lookup fails
with "The CAPTCHA solver (Tesseract) is not installed on the server, so the bill cannot be checked.":

```bash
sudo apt-get install -y tesseract-ocr
tesseract --version   # should print 5.x
```

### Configuration (`appsettings.json`, section `Captcha`)

| Key | Default | Meaning |
|---|---|---|
| `TesseractPath` | `tesseract` | Path to the tesseract binary (or a name on `PATH`). |
| `MaxAttempts` | `3` | Fresh-CAPTCHA retries per lookup (1–5). |
| `TimeoutSeconds` | `15` | Per-call tesseract timeout. |

Environment overrides use the usual ASP.NET Core names, e.g.
`Captcha__TesseractPath=/usr/bin/tesseract`.

### Proof

A real LESCO bill fetched end to end with this solver is saved at
`docs/captcha-samples/bill-proof-04115111184500.html`
(Nafeesa Khatoon Siddiqui, Rs 1,784, ref 04115111184500).
