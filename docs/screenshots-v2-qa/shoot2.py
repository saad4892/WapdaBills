#!/usr/bin/env python3
"""Phase 3 QA follow-up: mega menu, drawer accordion, console errors."""
import json, subprocess, sys, time, urllib.request, base64, os

BASE = "http://127.0.0.1:5022"
OUT = "/home/hatch/workspace/wapda-bills/docs/screenshots-v2-qa"
import websocket

CHROME = ["google-chrome", "--headless=new", "--no-sandbox",
          "--remote-debugging-port=9224", "--user-data-dir=/tmp/wapda-qa-profile2",
          "--hide-scrollbars", "--disable-gpu", "about:blank"]
proc = subprocess.Popen(CHROME, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
try:
    for _ in range(30):
        try:
            tabs = json.load(urllib.request.urlopen("http://127.0.0.1:9224/json"))
            break
        except Exception:
            time.sleep(0.5)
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
                return msg.get("result", {})
    def ev(expr):
        r = cmd("Runtime.evaluate", {"expression": expr, "returnByValue": True, "awaitPromise": True})
        return r.get("result", {}).get("value")
    def shot(name, width, height=900):
        cmd("Emulation.setDeviceMetricsOverride", {"width": width, "height": height, "deviceScaleFactor": 1, "mobile": width < 500})
        time.sleep(0.5)
        r = cmd("Page.captureScreenshot", {"format": "png", "captureBeyondViewport": False})
        with open(os.path.join(OUT, name + ".png"), "wb") as f:
            f.write(base64.b64decode(r["data"]))
        print("shot", name)
    cmd("Runtime.enable"); cmd("Page.enable")

    # mega menu via correct trigger
    cmd("Page.navigate", {"url": BASE + "/"})
    time.sleep(1.5)
    cmd("Emulation.setDeviceMetricsOverride", {"width": 1440, "height": 900, "deviceScaleFactor": 1, "mobile": False})
    print("mega click:", ev("document.querySelectorAll('.nav-trigger')[0].click(); 'clicked: ' + document.querySelectorAll('.nav-panel')[0].className + ' expanded=' + document.querySelectorAll('.nav-trigger')[0].getAttribute('aria-expanded')"))
    time.sleep(0.8)
    shot("mega-menu-open-1440", 1440, 900)
    # close via Escape / click elsewhere
    ev("document.body.click()")
    time.sleep(0.5)
    print("after body click:", ev("document.querySelectorAll('.nav-panel')[0].className"))

    # drawer accordion expand at 375
    cmd("Page.navigate", {"url": BASE + "/"})
    time.sleep(1.5)
    cmd("Emulation.setDeviceMetricsOverride", {"width": 375, "height": 800, "deviceScaleFactor": 1, "mobile": True})
    ev("document.querySelector('.nav-toggle')?.click()")
    time.sleep(0.7)
    print("drawer accordion click:", ev("""(() => { const b = document.querySelector('.drawer-acc-trigger, .mobile-drawer [aria-expanded]');
      if (!b) return 'no accordion trigger found: ' + document.querySelector('.mobile-drawer').innerHTML.slice(0,400);
      b.click(); return 'clicked ' + b.textContent.trim() + ' expanded=' + b.getAttribute('aria-expanded'); })()"""))
    time.sleep(0.7)
    shot("drawer-accordion-375", 375, 800)

    # console errors sweep: load key pages, drain Runtime events after each nav
    def drain():
        out = []
        ws.settimeout(0.3)
        try:
            while True:
                msg = json.loads(ws.recv())
                m = msg.get("method")
                if m == "Runtime.exceptionThrown":
                    out.append("EXC " + str(msg["params"]["exceptionDetails"].get("text"))[:200])
                elif m == "Runtime.consoleAPICalled" and msg["params"]["type"] == "error":
                    out.append("ERR " + " ".join(str(a.get("value", "")) for a in msg["params"]["args"])[:200])
        except Exception:
            pass
        finally:
            ws.settimeout(30)
        return out
    for slug, url in [("home", "/"), ("lesco", "/lesco-bill"), ("punjab", "/punjab-electricity-bills"),
                      ("faqs", "/faqs"), ("contact", "/contact-us"), ("privacy", "/privacy-policy"),
                      ("guides", "/guides"), ("admin-login", "/admin/login")]:
        cmd("Page.navigate", {"url": BASE + url})
        time.sleep(1.2)
        print(f"console {slug}: {drain()}")
    print("DONE")
finally:
    proc.terminate()
