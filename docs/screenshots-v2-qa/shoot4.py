#!/usr/bin/env python3
"""Phase 3 QA: admin login + content save test (local-only env-var credential)."""
import json, subprocess, sys, time, urllib.request, base64, os
import websocket

PW = os.environ["QA_ADMIN_PW"]
BASE = "http://127.0.0.1:5022"
OUT = "/home/hatch/workspace/wapda-bills/docs/screenshots-v2-qa"
CHROME = ["google-chrome", "--headless=new", "--no-sandbox",
          "--remote-debugging-port=9227", "--user-data-dir=/tmp/wapda-qa-profile5",
          "--hide-scrollbars", "--disable-gpu", "about:blank"]
proc = subprocess.Popen(CHROME, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
try:
    for _ in range(30):
        try:
            tabs = json.load(urllib.request.urlopen("http://127.0.0.1:9227/json")); break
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
    def shot(name, width, height=900, full=True):
        cmd("Emulation.setDeviceMetricsOverride", {"width": width, "height": height, "deviceScaleFactor": 1, "mobile": width < 500})
        time.sleep(0.5)
        r = cmd("Page.captureScreenshot", {"format": "png", "captureBeyondViewport": full})
        with open(os.path.join(OUT, name + ".png"), "wb") as f:
            f.write(base64.b64decode(r["data"]))
        print("shot", name)

    # 1. login page, wrong password first (should fail), then correct
    cmd("Page.navigate", {"url": BASE + "/admin/login"})
    time.sleep(1.5)
    print("wrong-pw:", ev("""(() => { const f = document.querySelector('form');
      f.querySelector('input[name=username]').value = 'admin';
      f.querySelector('input[name=password]').value = 'definitely-wrong';
      f.submit(); return 'submitted'; })()"""))
    time.sleep(1.5)
    print("after wrong pw:", ev("location.pathname + ' | err=' + (document.querySelector('.alert, .field-error, [class*=error]')?.textContent || document.body.innerText.slice(0,120))"))
    print("login:", ev("""(() => { const f = document.querySelector('form');
      f.querySelector('input[name=username]').value = 'admin';
      f.querySelector('input[name=password]').value = %s;
      f.submit(); return 'submitted'; })()""" % json.dumps(PW)))
    time.sleep(2.0)
    print("after login:", ev("location.pathname + ' | h1=' + (document.querySelector('h1')?.textContent || '')"))
    shot("admin-desk-1440", 1440, 900)
    shot("admin-desk-375", 375, 800)

    # 2. content group page (home), submit unchanged -> verifies save path
    cmd("Page.navigate", {"url": BASE + "/admin/content/home"})
    time.sleep(1.5)
    print("content page:", ev("location.pathname + ' | h1=' + (document.querySelector('h1')?.textContent || '') + ' | fields=' + document.querySelectorAll('form input, form textarea').length"))
    print("save:", ev("""(() => { const f = document.querySelector('form[action*=\"/admin/content\"]') || document.querySelector('form');
      if (!f) return 'no form';
      f.submit(); return 'submitted ' + f.action; })()"""))
    time.sleep(2.0)
    print("after save:", ev("location.pathname + ' | saved=' + (document.body.innerText.includes('saved') ? 'YES' : 'no') + ' | ' + (document.querySelector('.alert, [class*=saved], [class*=success]')?.textContent || '').trim()"))
    shot("admin-content-home-1440", 1440, 900)
    print("DONE")
finally:
    proc.terminate()
