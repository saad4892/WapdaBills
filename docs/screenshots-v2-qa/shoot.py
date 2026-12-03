#!/usr/bin/env python3
"""Phase 3 QA screenshot harness for WapdaBills (CDP)."""
import json, subprocess, sys, time, urllib.request, base64, os, signal

BASE = "http://127.0.0.1:5022"
OUT = "/home/hatch/workspace/wapda-bills/docs/screenshots-v2-qa"
os.makedirs(OUT, exist_ok=True)

import websocket

CHROME = ["google-chrome", "--headless=new", "--no-sandbox",
          "--remote-debugging-port=9223", "--user-data-dir=/tmp/wapda-qa-profile",
          "--hide-scrollbars", "--disable-gpu", "about:blank"]
proc = subprocess.Popen(CHROME, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
try:
    for _ in range(30):
        try:
            tabs = json.load(urllib.request.urlopen("http://127.0.0.1:9223/json"))
            break
        except Exception:
            time.sleep(0.5)
    else:
        sys.exit("chrome did not start")

    page = [t for t in tabs if t["type"] == "page"][0]
    ws = websocket.create_connection(page["webSocketDebuggerUrl"], suppress_origin=True)
    mid = 0
    def cmd(method, params=None):
        global mid
        mid += 1
        ws.send(json.dumps({"id": mid, "method": method, "params": params or {}}))
        while True:
            msg = json.loads(ws.recv())
            if msg.get("id") == mid:
                if "error" in msg:
                    raise RuntimeError(f"{method}: {msg['error']}")
                return msg.get("result", {})
    def ev_eval(expr):
        r = cmd("Runtime.evaluate", {"expression": expr, "returnByValue": True, "awaitPromise": True})
        return r.get("result", {}).get("value")
    def wait_idle(sec=1.2):
        time.sleep(sec)

    cmd("Runtime.enable")
    cmd("Page.enable")
    console_errors = []
    def drain_events(timeout=0.2):
        ws.settimeout(timeout)
        try:
            while True:
                msg = json.loads(ws.recv())
                m = msg.get("method")
                if m == "Runtime.exceptionThrown":
                    d = msg["params"]["exceptionDetails"]
                    console_errors.append(f"EXCEPTION: {d.get('text')} {d.get('exception', {}).get('description', '')[:200]}")
                elif m == "Runtime.consoleAPICalled" and msg["params"]["type"] in ("error", "warning"):
                    args = " ".join(str(a.get("value", a.get("description", ""))) for a in msg["params"]["args"])
                    console_errors.append(f"CONSOLE {msg['params']['type']}: {args[:300]}")
        except Exception:
            pass
        finally:
            ws.settimeout(30)

    def shot(name, width, height=900, full=True):
        cmd("Emulation.setDeviceMetricsOverride", {"width": width, "height": height,
             "deviceScaleFactor": 1, "mobile": width < 500})
        wait_idle(0.6)
        drain_events()
        params = {"format": "png", "captureBeyondViewport": full}
        r = cmd("Page.captureScreenshot", params)
        path = os.path.join(OUT, name + ".png")
        with open(path, "wb") as f:
            f.write(base64.b64decode(r["data"]))
        ov = ev_eval("JSON.stringify({sw: document.documentElement.scrollWidth, iw: window.innerWidth, sh: document.documentElement.scrollHeight})")
        print(f"{name}: {ov} -> {path}")
        return path

    def nav(url, width, name, height=900, full=True):
        console_errors.clear()
        cmd("Page.navigate", {"url": BASE + url})
        wait_idle(1.5)
        status = ev_eval("document.title + ' | ' + location.pathname")
        print(f"  nav {url} -> {status}")
        return shot(name, width, height, full)

    WIDTHS = [1440, 1920, 1366, 768, 375, 390, 430]
    PAGES = [
        ("home", "/"),
        ("lesco", "/lesco-bill"),
        ("punjab", "/punjab-electricity-bills"),
        ("missing", "/bill/result?company=xx&number=1&by=refno"),
        ("guide", "/guides/how-to-find-an-electricity-reference-number"),
        ("guides", "/guides"),
        ("faqs", "/faqs"),
        ("contact", "/contact-us"),
        ("privacy", "/privacy-policy"),
        ("admin-login", "/admin/login"),
        ("calculator", "/bill-calculator"),
    ]
    # GET pages x widths
    for slug, url in PAGES:
        for w in WIDTHS:
            try:
                nav(url, w, f"{slug}-{w}")
            except Exception as e:
                print(f"FAIL {slug}-{w}: {e}")
        if console_errors:
            print(f"  console issues {slug}: {console_errors}")
            console_errors.clear()

    # ---- Interactive: mobile drawer open/close at 375 ----
    cmd("Page.navigate", {"url": BASE + "/"})
    wait_idle(1.5)
    cmd("Emulation.setDeviceMetricsOverride", {"width": 375, "height": 800, "deviceScaleFactor": 1, "mobile": True})
    wait_idle(0.6)
    ev_eval("document.querySelector('.nav-toggle')?.click()")
    wait_idle(0.8)
    shot("drawer-open-375", 375, 800, full=False)
    ev_eval("document.querySelector('.nav-toggle')?.click()")
    wait_idle(0.6)
    shot("drawer-closed-375", 375, 800, full=False)
    print("drawer open state:", ev_eval("document.querySelector('.mobile-drawer')?.className + ' hidden=' + document.querySelector('.mobile-drawer')?.hidden"))

    # ---- Interactive: desktop mega menu ----
    cmd("Page.navigate", {"url": BASE + "/"})
    wait_idle(1.5)
    cmd("Emulation.setDeviceMetricsOverride", {"width": 1440, "height": 900, "deviceScaleFactor": 1, "mobile": False})
    wait_idle(0.6)
    ev_eval("document.querySelector('[data-nav-trigger]')?.click()")
    wait_idle(0.8)
    shot("mega-menu-open-1440", 1440, 900, full=False)

    # ---- Flow: bad bill number on home (inline error, no 500) ----
    cmd("Page.navigate", {"url": BASE + "/"})
    wait_idle(1.5)
    cmd("Emulation.setDeviceMetricsOverride", {"width": 1440, "height": 900, "deviceScaleFactor": 1, "mobile": False})
    ev_eval("""(() => { const f = document.querySelector('#bill-form');
      const num = f.querySelector('input[name=Number], input[name=number]');
      if (num) num.value = '123';
      f.submit(); return 'submitted'; })()""")
    wait_idle(2.0)
    shot("bill-bad-number-1440", 1440, 900)
    print("bad-number page:", ev_eval("location.pathname + ' | alert=' + (document.querySelector('.alert')?.textContent || 'none')"))
    # mobile variant
    cmd("Page.navigate", {"url": BASE + "/"})
    wait_idle(1.2)
    ev_eval("""(() => { const f = document.querySelector('#bill-form');
      const num = f.querySelector('input[name=Number], input[name=number]');
      if (num) num.value = '123'; f.submit(); })()""")
    wait_idle(2.0)
    shot("bill-bad-number-375", 375, 800)

    # ---- Flow: KE POST via homepage form ----
    cmd("Page.navigate", {"url": BASE + "/"})
    wait_idle(1.5)
    cmd("Emulation.setDeviceMetricsOverride", {"width": 1440, "height": 900, "deviceScaleFactor": 1, "mobile": False})
    print("ke submit:", ev_eval("""(() => { const f = document.querySelector('#bill-form');
      const sel = f.querySelector('select[name=Company], select[name=company]');
      if (!sel) return 'no company select';
      sel.value = 'ke'; sel.dispatchEvent(new Event('change', {bubbles:true}));
      const num = f.querySelector('input[name=Number], input[name=number]');
      if (num) num.value = '1234567890';
      f.submit(); return 'submitted ke'; })()"""))
    wait_idle(2.0)
    shot("ke-1440", 1440, 900)
    print("ke page:", ev_eval("location.pathname + ' | h1=' + (document.querySelector('h1')?.textContent || '')"))
    cmd("Emulation.setDeviceMetricsOverride", {"width": 375, "height": 800, "deviceScaleFactor": 1, "mobile": True})
    wait_idle(0.5)
    shot("ke-375", 375, 800)

    # ---- Flow: DISCO page empty-number submit ----
    cmd("Page.navigate", {"url": BASE + "/lesco-bill"})
    wait_idle(1.5)
    cmd("Emulation.setDeviceMetricsOverride", {"width": 1440, "height": 900, "deviceScaleFactor": 1, "mobile": False})
    print("disco empty submit:", ev_eval("""(() => { const f = document.querySelector('#bill-form');
      if (!f) return 'no form';
      const num = f.querySelector('input[name=Number], input[name=number]');
      if (num) num.value = '';
      f.submit(); return 'submitted empty'; })()"""))
    wait_idle(2.0)
    shot("disco-empty-submit-1440", 1440, 900)
    print("disco empty page:", ev_eval("location.pathname + ' | alert=' + (document.querySelector('.alert')?.textContent || 'none')"))

    # ---- FAQ open state ----
    cmd("Page.navigate", {"url": BASE + "/faqs"})
    wait_idle(1.5)
    cmd("Emulation.setDeviceMetricsOverride", {"width": 1440, "height": 900, "deviceScaleFactor": 1, "mobile": False})
    ev_eval("document.querySelector('details')?.setAttribute('open','')")
    wait_idle(0.6)
    shot("faqs-open-1440", 1440, 900, full=False)

    print("DONE")
finally:
    proc.terminate()
