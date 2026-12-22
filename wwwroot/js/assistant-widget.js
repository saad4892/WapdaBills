/* Apna Bills — floating Meter Dost widget (every page except
   /assistant). The chat itself is assistant.js (same backend, same
   localStorage conversation key as the /assistant page); this file only
   owns open / close, plus the draggable launcher (Saad 2026-12-09):
   grab the character and move it anywhere on the site — a short tap
   still opens the chat, a drag moves it and the spot is remembered
   (localStorage "meterDostPos") across pages and reloads. The panel
   opens next to wherever the character sits (above it, flipped below
   when there is no room); on mobile it stays the full-width bottom
   sheet. The floating character is _MeterDost's #meterTap button —
   assistant.js also wiggles it on tap, which is harmless. */
(function () {
    "use strict";

    var widget = document.getElementById("assistantWidget");
    if (!widget) return;
    var panel = document.getElementById("assistantWidgetPanel");
    var closeBtn = document.getElementById("assistantWidgetClose");
    var fab = document.getElementById("assistantWidgetFab");
    var bubble = document.getElementById("assistantWidgetBubble");
    var fabBtn = document.getElementById("meterTap");
    var input = document.getElementById("assistantInput");
    if (!panel || !fabBtn || !fab) return;

    var DRAG_THRESHOLD = 8;   /* px: less than this is a tap, not a drag */
    var EDGE = 8;             /* px: keep the launcher this far inside the viewport */
    var PANEL_GAP = 12;       /* px: gap between the launcher and the panel */
    var BUBBLE_GAP = -2;      /* px vs launcher box; SVG body is inset ~14px, so visible gap stays small (Saad 2026-12-21) */
    var BUBBLE_FLIP_AT = 280; /* px: bubble flips to the other side near the edge */
    var POS_KEY = "meterDostPos";
    var BUBBLE_HIDE_KEY = "meterDostBubbleHidden"; /* session only */

    var placed = false;       /* true once the launcher has an explicit position */
    var dragging = false;
    var suppressClick = false;
    var activePointerId = null;
    var startX = 0, startY = 0, startLeft = 0, startTop = 0, startW = 0, startH = 0;
    var resizeTimer = null;

    function isRtl() { return document.documentElement.dir === "rtl"; }
    function isDesktop() { return window.matchMedia("(min-width: 1024px)").matches; }

    function isOpen() { return panel.classList.contains("is-open"); }

    /* ---------- position helpers ---------- */
    function clampLeft(left, w) {
        var max = window.innerWidth - w - EDGE;
        if (max < EDGE) return EDGE;
        return Math.min(Math.max(left, EDGE), max);
    }
    function clampTop(top, h) {
        var max = window.innerHeight - h - EDGE;
        if (max < EDGE) return EDGE;
        return Math.min(Math.max(top, EDGE), max);
    }

    function applyPos(left, top) {
        placed = true;
        fab.classList.add("is-placed");
        fab.style.left = Math.round(left) + "px";
        fab.style.top = Math.round(top) + "px";
    }

    function savePos() {
        try {
            var r = fab.getBoundingClientRect();
            localStorage.setItem(POS_KEY, JSON.stringify({ left: Math.round(r.left), top: Math.round(r.top) }));
        } catch (e) { /* storage unavailable (private mode) — drag still works */ }
    }

    function loadPos() {
        try {
            var raw = localStorage.getItem(POS_KEY);
            if (!raw) return false;
            var pos = JSON.parse(raw);
            if (!pos || !isFinite(pos.left) || !isFinite(pos.top)) return false;
            var r = fab.getBoundingClientRect();
            applyPos(clampLeft(pos.left, r.width), clampTop(pos.top, r.height));
            return true;
        } catch (e) { return false; }
    }

    /* Greeting bubble: sits beside the launcher (tight gap, bottom edge
       18px above the launcher's bottom edge, like the default CSS).
       Flips to the other side when the launcher is near the edge. */
    function placeBubble() {
        if (!bubble) return;
        if (!placed) {
            bubble.style.left = ""; bubble.style.right = "";
            bubble.style.top = ""; bubble.style.bottom = "";
            bubble.classList.remove("bubble-flip");
            return;
        }
        var r = fab.getBoundingClientRect();
        var vw = window.innerWidth, vh = window.innerHeight;
        bubble.style.bottom = Math.round(vh - r.bottom + 18) + "px";
        bubble.style.top = "";
        var flip;
        if (isRtl()) {
            flip = r.right > vw - BUBBLE_FLIP_AT;
            if (flip) {
                bubble.style.right = Math.round(vw - r.left + BUBBLE_GAP) + "px";
                bubble.style.left = "";
            } else {
                bubble.style.left = Math.round(r.right + BUBBLE_GAP) + "px";
                bubble.style.right = "";
            }
        } else {
            flip = r.left < BUBBLE_FLIP_AT;
            if (flip) {
                bubble.style.left = Math.round(r.right + BUBBLE_GAP) + "px";
                bubble.style.right = "";
            } else {
                bubble.style.right = Math.round(vw - r.left + BUBBLE_GAP) + "px";
                bubble.style.left = "";
            }
        }
        bubble.classList.toggle("bubble-flip", flip);
        /* Small screens: never let the bubble run off either edge. */
        var bw = bubble.offsetWidth;
        if (bw && bubble.style.left) {
            var bl = parseFloat(bubble.style.left);
            if (bl + bw > vw - EDGE) bubble.style.left = Math.max(EDGE, vw - bw - EDGE) + "px";
            if (bl < EDGE) bubble.style.left = EDGE + "px";
        }
        if (bw && bubble.style.right) {
            var br = parseFloat(bubble.style.right);
            if (br + bw > vw - EDGE) bubble.style.right = Math.max(EDGE, vw - bw - EDGE) + "px";
            if (br < EDGE) bubble.style.right = EDGE + "px";
        }
    }

    /* ---------- chat panel: next to the launcher ---------- */
    function clearPanelPos() {
        panel.style.left = ""; panel.style.right = "";
        panel.style.top = ""; panel.style.bottom = "";
        panel.classList.remove("panel-below");
    }

    function positionPanel() {
        /* Mobile keeps the full-width bottom sheet from CSS. */
        if (!isDesktop() || !placed) { clearPanelPos(); return; }
        var vw = window.innerWidth, vh = window.innerHeight;
        var panelW = Math.min(340, vw - 32);
        var panelH = Math.min(520, vh - 140);
        var r = fab.getBoundingClientRect();
        var below = (r.top - PANEL_GAP - panelH) < EDGE;
        if (below) {
            var top = Math.min(r.bottom + PANEL_GAP, vh - EDGE - panelH);
            if (top < EDGE) top = EDGE;
            panel.style.top = Math.round(top) + "px";
            panel.style.bottom = "";
            panel.classList.add("panel-below");
        } else {
            panel.style.bottom = Math.round(vh - r.top + PANEL_GAP) + "px";
            panel.style.top = "";
            panel.classList.remove("panel-below");
        }
        if (isRtl()) {
            var left = Math.min(Math.max(r.left, EDGE), vw - panelW - EDGE);
            if (left < EDGE) left = EDGE;
            panel.style.left = Math.round(left) + "px";
            panel.style.right = "";
        } else {
            var right = vw - r.right;
            if (vw - right - panelW < EDGE) right = vw - panelW - EDGE;
            if (right < EDGE) right = EDGE;
            panel.style.right = Math.round(right) + "px";
            panel.style.left = "";
        }
    }

    function open() {
        positionPanel();
        panel.classList.add("is-open");
        widget.classList.add("panel-open");
        panel.setAttribute("aria-hidden", "false");
        fabBtn.setAttribute("aria-expanded", "true");
        /* Desktop only: focus the input. On mobile the keyboard would
           pop up uninvited, so the user taps the field instead. */
        if (window.matchMedia("(min-width: 1024px)").matches && input) input.focus();
    }

    /* Spoken greeting (Saad 2026-12-22): clicking Meter Dost speaks a
       2-line Urdu greeting with the browser's free speechSynthesis;
       closing the chat stops the voice at once. Robustness notes
       (Saad reported silence 2026-12-23):
       - Voices load async: getVoices() is often [] on first click, so
         preload at init and wait briefly for voiceschanged.
       - Chrome silently drops an utterance whose lang has NO matching
         installed voice (most Windows Chromes have no Urdu voice), so
         fall back: Urdu voice -> Urdu script; Hindi voice (usually
         present) -> same lines in Devanagari, spoken almost identically;
         otherwise Roman Urdu on an English voice so it still speaks.
       - cancel() in the same tick as speak() eats the utterance in
         Chrome: only cancel when actually speaking, then delay speak.
       - Keep a live reference (Chrome GCs unreferenced utterances) and
         resume() periodically (Chrome pauses long remote-voice speech). */
    var GREETING_UR = "السلام علیکم! میں میٹر دوست ہوں، آپ کا بجلی کے بل کا مددگار۔ اپنی کمپنی اور چودہ ہندسوں کا ریفرنس نمبر بتائیں، میں آپ کا بل نکال دیتا ہوں۔";
    var GREETING_HI = "अस्सलामु अलैकुम! मैं मीटर दोस्त हूँ, आपका बिजली के बिल का मददगार। अपनी कंपनी और चौदह अंकों का रेफरेंस नंबर बताइए, मैं आपका बिल निकाल देता हूँ।";
    var GREETING_ROMAN = "Assalam-o-Alaikum! Main Meter Dost hoon, aapka bijli bill assistant. Apni company aur 14-digit reference number batayein, main aapka bill check kar dunga.";
    var cachedVoices = [];
    var speakGen = 0;        /* bumped on stop/new greeting: kills pending speaks */
    var liveUtter = null;    /* anti-GC reference while speaking */
    var resumeTimer = null;

    function loadVoices() {
        try { cachedVoices = window.speechSynthesis.getVoices() || []; } catch (e) { cachedVoices = []; }
        return cachedVoices;
    }
    if ("speechSynthesis" in window) {
        loadVoices();
        try { window.speechSynthesis.addEventListener("voiceschanged", loadVoices); } catch (e) { /* older browser */ }
    }

    function stopSpeaking() {
        speakGen++;
        liveUtter = null;
        if (resumeTimer) { clearInterval(resumeTimer); resumeTimer = null; }
        try { if ("speechSynthesis" in window) window.speechSynthesis.cancel(); } catch (e) { /* no TTS */ }
    }

    /* Pick voice+text tier. tier 0 = Urdu, 1 = Hindi script, 2 = Roman. */
    function pickGreeting(voices, minTier) {
        var tiers = [
            { text: GREETING_UR, lang: "ur-PK", match: function (l) { return l === "ur-pk" ? 100 : (l.indexOf("ur") === 0 ? 80 : -1); } },
            { text: GREETING_HI, lang: "hi-IN", match: function (l) { return l === "hi-in" ? 100 : (l.indexOf("hi") === 0 ? 80 : -1); } },
            { text: GREETING_ROMAN, lang: "en-IN", match: function (l) { return l === "en-in" ? 100 : (l.indexOf("en") === 0 ? 80 : -1); } }
        ];
        for (var t = minTier; t < tiers.length; t++) {
            var best = null, bestScore = -1;
            for (var i = 0; i < voices.length; i++) {
                var lang = (voices[i].lang || "").toLowerCase().replace("_", "-");
                var score = tiers[t].match(lang);
                if (score < 0) continue;
                var name = (voices[i].name || "").toLowerCase();
                if (/natural|neural|online|premium|enhanced/.test(name)) score += 20;
                if (voices[i].localService === false) score += 5;
                if (score > bestScore) { bestScore = score; best = voices[i]; }
            }
            if (best) return { tier: t, text: tiers[t].text, lang: best.lang || tiers[t].lang, voice: best };
        }
        /* No known voice at all: Roman text on the browser default. */
        return { tier: 2, text: GREETING_ROMAN, lang: "en-US", voice: null };
    }

    function speakGreeting() {
        if (!("speechSynthesis" in window) || typeof SpeechSynthesisUtterance === "undefined") return;
        var gen = ++speakGen;
        var voices = loadVoices();
        if (!voices.length) {
            /* Voices not loaded yet: wait for voiceschanged (max 800ms,
               still inside the click's user-activation window). */
            var waited = false;
            var proceed = function () {
                if (waited || gen !== speakGen) return;
                waited = true;
                speakNow(gen, loadVoices(), 0);
            };
            try { window.speechSynthesis.addEventListener("voiceschanged", proceed, { once: true }); } catch (e) { /* fall through to timer */ }
            setTimeout(proceed, 800);
            return;
        }
        speakNow(gen, voices, 0);
    }

    function speakNow(gen, voices, minTier) {
        if (gen !== speakGen) return;
        var pick = pickGreeting(voices, minTier);
        var utter = new SpeechSynthesisUtterance(pick.text);
        utter.lang = pick.lang;
        if (pick.voice) utter.voice = pick.voice;
        utter.rate = 0.92;
        utter.pitch = 1.0;
        utter.volume = 1;
        liveUtter = utter;
        var done = function () {
            if (liveUtter === utter) liveUtter = null;
            if (resumeTimer) { clearInterval(resumeTimer); resumeTimer = null; }
        };
        utter.onend = done;
        utter.onerror = function (ev) {
            done();
            /* Voice/language unavailable: retry once on the next tier.
               interrupted/canceled means we stopped it on purpose. */
            var err = ev && ev.error;
            if (gen === speakGen && err !== "interrupted" && err !== "canceled" && pick.tier < 2) {
                speakNow(gen, voices, pick.tier + 1);
            }
        };
        var synth = window.speechSynthesis;
        var launch = function () {
            if (gen !== speakGen) return;
            try { synth.resume(); } catch (e) { /* not paused */ }
            try { synth.speak(utter); } catch (e) { done(); return; }
            /* Chrome pauses remote voices after ~15s: nudge resume. */
            if (resumeTimer) clearInterval(resumeTimer);
            resumeTimer = setInterval(function () {
                try {
                    if (synth.speaking && !synth.paused) synth.resume();
                    else if (!synth.speaking && !synth.pending) done();
                } catch (e) { done(); }
            }, 5000);
        };
        if (synth.speaking || synth.pending) {
            /* Cancel-then-speak same tick drops the utterance: delay. */
            try { synth.cancel(); } catch (e) { /* ignore */ }
            setTimeout(launch, 120);
        } else {
            launch();
        }
    }

    function close() {
        stopSpeaking();
        panel.classList.remove("is-open");
        widget.classList.remove("panel-open");
        panel.setAttribute("aria-hidden", "true");
        fabBtn.setAttribute("aria-expanded", "false");
        placeBubble();
    }

    /* ---------- drag the launcher ---------- */
    function onPointerDown(e) {
        if (!e.isPrimary) return;
        if (e.pointerType === "mouse" && e.button !== 0) return;
        activePointerId = e.pointerId;
        dragging = false;
        startX = e.clientX; startY = e.clientY;
        var r = fab.getBoundingClientRect();
        startLeft = r.left; startTop = r.top; startW = r.width; startH = r.height;
    }

    function onPointerMove(e) {
        if (activePointerId === null || e.pointerId !== activePointerId) return;
        var dx = e.clientX - startX, dy = e.clientY - startY;
        if (!dragging) {
            if (Math.hypot(dx, dy) <= DRAG_THRESHOLD) return;
            dragging = true;
            suppressClick = true;
            widget.classList.add("is-dragging");
            try { fab.setPointerCapture(e.pointerId); } catch (err) { /* synthetic events */ }
            applyPos(startLeft, startTop);
        }
        if (e.cancelable) e.preventDefault();
        applyPos(clampLeft(startLeft + dx, startW), clampTop(startTop + dy, startH));
    }

    function endDrag() {
        if (activePointerId === null) return;
        activePointerId = null;
        if (!dragging) return;
        dragging = false;
        widget.classList.remove("is-dragging");
        savePos();
        placeBubble();
        if (isOpen()) positionPanel();
        /* The click that follows a drag must not open the panel. The
           capture-phase click handler below consumes it; this timeout
           is only a fallback in case no click arrives. */
        setTimeout(function () { suppressClick = false; }, 200);
    }

    fab.addEventListener("pointerdown", onPointerDown);
    fab.addEventListener("pointermove", onPointerMove, { passive: false });
    fab.addEventListener("pointerup", endDrag);
    fab.addEventListener("pointercancel", endDrag);
    /* A drag ends in a click on the launcher — swallow that one click
       so a drag never opens (or closes) the chat. Capture phase runs
       before the button's own click handler. */
    fab.addEventListener("click", function (e) {
        if (!suppressClick) return;
        e.stopPropagation();
        e.preventDefault();
        suppressClick = false;
    }, true);

    /* ---------- resize: keep the launcher (and the open panel) in view ---------- */
    window.addEventListener("resize", function () {
        if (resizeTimer) clearTimeout(resizeTimer);
        resizeTimer = setTimeout(function () {
            if (!placed) return;
            var r = fab.getBoundingClientRect();
            applyPos(clampLeft(r.left, r.width), clampTop(r.top, r.height));
            placeBubble();
            if (isOpen()) positionPanel();
        }, 100);
    });

    /* ---------- open / close (unchanged behaviour) ---------- */
    fabBtn.setAttribute("aria-expanded", "false");
    fabBtn.setAttribute("aria-controls", "assistantWidgetPanel");
    fabBtn.addEventListener("click", function () {
        /* Greeting: the character bounces and waves while the panel opens. */
        var fabEl = document.getElementById("assistantWidgetFab");
        if (fabEl) {
            fabEl.classList.remove("greeting");
            void fabEl.offsetWidth; /* restart the animation */
            fabEl.classList.add("greeting");
            setTimeout(function () { fabEl.classList.remove("greeting"); }, 1000);
        }
        if (isOpen()) close(); else { open(); speakGreeting(); }
    });
    if (closeBtn) closeBtn.addEventListener("click", close);
    document.addEventListener("keydown", function (e) {
        if (e.key === "Escape" && isOpen()) close();
    });

    /* Mobile sheet drag (Saad 2026-12-22): drag the open panel down
       by its head/handle; past 90px it closes, otherwise it snaps
       back. Desktop panel is not a sheet, so this is mobile only. */
    var panelDragY = null, panelDragDy = 0;
    panel.addEventListener("pointerdown", function (e) {
        if (isDesktop() || !isOpen() || !e.isPrimary) return;
        var head = panel.querySelector(".assistant-chat__head");
        var r = panel.getBoundingClientRect();
        var inHandle = e.clientY - r.top <= 28;
        if (!inHandle && !(head && head.contains(e.target))) return;
        if (e.target.closest("button")) return;
        panelDragY = e.clientY; panelDragDy = 0;
        panel.classList.add("is-dragging");
        try { panel.setPointerCapture(e.pointerId); } catch (err) { /* synthetic */ }
    });
    panel.addEventListener("pointermove", function (e) {
        if (panelDragY === null) return;
        panelDragDy = Math.max(0, e.clientY - panelDragY);
        panel.style.transform = "translateY(" + panelDragDy + "px)";
    });
    function endPanelDrag() {
        if (panelDragY === null) return;
        var shouldClose = panelDragDy > 90;
        panelDragY = null; panelDragDy = 0;
        panel.classList.remove("is-dragging");
        panel.style.transform = "";
        if (shouldClose) close();
    }
    panel.addEventListener("pointerup", endPanelDrag);
    panel.addEventListener("pointercancel", endPanelDrag);

    /* Greeting bubble cross (Saad 2026-12-22): hide for this browser
       session only — sessionStorage, so it returns on the next visit. */
    var bubbleClose = document.getElementById("assistantWidgetBubbleClose");
    try {
        if (bubble && sessionStorage.getItem(BUBBLE_HIDE_KEY) === "1") {
            bubble.classList.add("is-hidden");
        }
    } catch (e) { /* storage unavailable — bubble just shows */ }
    if (bubble && bubbleClose) {
        bubbleClose.addEventListener("click", function () {
            bubble.classList.add("is-hidden");
            try { sessionStorage.setItem(BUBBLE_HIDE_KEY, "1"); } catch (e) { /* ignore */ }
        });
    }

    /* Restore the dropped spot (clamped to this viewport). */
    if (loadPos()) placeBubble();
})();
