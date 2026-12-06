# Bill-check loader overlay (Sample 1) — verification shots

Sample 1 from the loader-samples page, bound to the live checker
(commit: see `git log` — "Add Sample 1 bill-check loader overlay").
The overlay is the demo `#ovDark` reproduced verbatim: fixed
full-screen, `rgba(3, 40, 28, 0.9)` + `backdrop-filter: blur(3px)`,
120×120 `loader-bolt.gif` (exact bytes from the samples page,
24 frames, 70 ms/frame), heading + sub-line, z-index 9999.

## Screenshots (local app, port 5023, real LESCO fetch 04115111184500)

- `overlay-en-1440.png` — overlay mid-flight, desktop 1440×900, EN
  ("Checking your bill…"). GIF frame caught mid-rotation (bolt diagonal).
- `overlay-en-390.png` — same, mobile 390×844, EN.
- `overlay-ur-1440.png` — same, desktop 1440×900, UR
  ("Bill check ho raha hai…" + sub-line). RTL page behind, blurred.
- `overlay-ur-390.png` — same, mobile 390×844, UR.
- `overlay-invalid-1440.png` — number "123" submitted: validation
  alert "Enter the 14-digit reference number.", NO overlay, button enabled.
- `result-after-loader-1440.png` — (not captured: the CDP eval context
  is destroyed by the POST navigation; see below instead.)
- `after-back-1440.png` — (not captured: same navigation limitation.)
- `pageshow-test-1440.png` — pageshow handler test: overlay forced
  visible + button disabled, then `pageshow` dispatched → overlay
  hidden, button enabled. Verified in the run output.
- `measure-1440.png` — computed-style check (see run output):
  fixed, inset 0, z-index 9999, flex column, gap 16px, padding 24px,
  background rgba(3, 40, 28, 0.9), backdrop-filter blur(3px),
  img 120×120, title 20px/700, sub 15.2px/opacity 0.85/#b9d8c2,
  max-width 40ch, overlay 1440×900 = viewport.

## End-to-end proof (curl, same local app)

- POST /Bill/Open (LESCO 04115111184500) → 302 to
  /Bill/Result?company=lesco&number=04115111184500&by=refno
- GET result → 200, contains "Nafeesa Khatoon Siddiqui" and "1,784".
- Result page contains 0 occurrences of `bill-loader` — the overlay
  cannot persist after the result renders.
- Back navigation from the result page performs a full reload in
  headless Chrome (bfcache not used), so the overlay starts hidden;
  the pageshow handler covers the bfcache-restore case as well.

## Known differences vs the samples page (honest)

- The demo title font is Sora; the live site renders its own font
  stack (Plus Jakarta Sans). Size (1.25rem) and weight (700) match.
- In UR (RTL) mode the trailing "…" of the Roman-Urdu title renders
  at the visual left ("…Bill check ho raha hai") — standard bidi
  behaviour for Latin text in an RTL paragraph; same as the sample
  would render.
- The old button spinner + "Fetching live bill (10–20s)..." label
  change are removed; the overlay is the only loader now. The
  `data-msg-checking` attribute and the `checker.msg.checking`
  dictionary entry remain (unused by the checker now, harmless).
