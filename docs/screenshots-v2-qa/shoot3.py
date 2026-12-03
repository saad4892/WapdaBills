#!/usr/bin/env python3
"""Phase 3 QA re-shoot after fixes: home + lesco at all widths, with measurements."""
import json, subprocess, sys, time, urllib.request, base64, os
import websocket

BASE = "http://127.0.0.1:5022"
OUT = "/home/hatch/workspace/wapda-bills/docs/screenshots-v2-qa"
CHROME = ["google-chrome", "--headless=new", "--no-sandbox",
          "--remote-debugging-port=9226", "--user-data-dir=/tmp/wapda-qa-profile4",
          "--hide-scrollbars", "--disable-gpu", "about:blank"]
proc = subprocess.Popen(CHROME, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
try:
    for _ in range(30):
        try:
            tabs = json.load(urllib.request.urlopen("http://127.0.0.1:9226/json")); break
        except Exception: time.sleep(0.5)
    page = [t for t in tabs if t["type"] == "page"][0]
    ws = websocket.create_connection(page["webSocketDebuggerUrl"], suppress_origin=True)
    mid = 0
    def cmd(m, p=None):
        global mid; mid += 1
        ws.send(json.dumps({"id": mid, "method": m, "params": p or {}}))
        while True:
            r = json.loads(ws.recv())
            if r.get("id") == mid: return r.get("result", {})
    def ev(e):
        return cmd("Runtime.evaluate", {"expression": e, "returnByValue": True, "awaitPromise": True}).get("result", {}).get("value")
    cmd("Runtime.enable"); cmd("Page.enable")
    WIDTHS = [1440, 1920, 1366, 768, 375, 390, 430]
    for slug, url in [("home", "/"), ("lesco", "/lesco-bill")]:
        for w in WIDTHS:
            cmd("Page.navigate", {"url": BASE + url})
            time.sleep(1.4)
            cmd("Emulation.setDeviceMetricsOverride", {"width": w, "height": 900, "deviceScaleFactor": 1, "mobile": w < 500})
            time.sleep(0.5)
            r = cmd("Page.captureScreenshot", {"format": "png", "captureBeyondViewport": True})
            with open(os.path.join(OUT, f"{slug}-{w}.png"), "wb") as f:
                f.write(base64.b64decode(r["data"]))
            m = ev("""(() => {
              const inp = document.querySelector('#bill-form .bill-number');
              const cs = getComputedStyle(inp);
              const cv = document.createElement('canvas').getContext('2d');
              cv.font = cs.fontWeight + ' ' + cs.fontSize + ' ' + cs.fontFamily;
              const ph = inp.getAttribute('placeholder');
              const pill = document.querySelector('.bill-tool__head .pill').getBoundingClientRect();
              const head = document.querySelector('.bill-tool__head').getBoundingClientRect();
              const intro = document.querySelector('.bill-tool__head p').getBoundingClientRect();
              return JSON.stringify({ph, phW: Math.round(cv.measureText(ph).width),
                inner: Math.round(inp.clientWidth - parseFloat(cs.paddingLeft) - parseFloat(cs.paddingRight)),
                font: cs.fontSize, scrollW: document.documentElement.scrollWidth, innerW: window.innerWidth,
                pillTop: Math.round(pill.top - head.top), pillLeft: Math.round(pill.left),
                introBottom: Math.round(intro.bottom - head.top)});
            })()""")
            print(f"{slug}-{w}: {m}")
    print("DONE")
finally:
    proc.terminate()
