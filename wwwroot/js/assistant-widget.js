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
        /* Vertically centre the bubble on the character so the tail
           points at the avatar's middle wherever it was dragged
           (Saad 2026-12-23: tail/cross looked misaligned in Urdu). */
        var bh = bubble.offsetHeight || 48;
        var bubbleBottom = vh - (r.top + r.height / 2) - bh / 2;
        bubbleBottom = Math.max(EDGE, Math.min(bubbleBottom, vh - bh - EDGE));
        bubble.style.bottom = Math.round(bubbleBottom) + "px";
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

    /* Spoken greeting (Saad 2026-12-22/23): clicking Meter Dost plays a
       pre-recorded REAL Urdu FEMALE audio file, slowed down, NOT browser
       speechSynthesis -- Saad's Chrome has no Urdu voice and fell back to
       Hindi, which he rejected; male Piper voice also replaced on his
       order (ladki ki awaaz, slow). Lines spoken:
       "Assalam-o-Alaikum! Main Meter Dost hoon, aapka bijli ke bill ka
       maddadgar. Apni company aur chaudah hindsay ka reference number
       batayein, main aapka bill nikaal deti hoon."
       Closing the chat stops the audio at once. */
    var greetingAudio = null;
    var meterEl = document.getElementById("meterDost");

    /* Lip-sync (Saad 2026-12-23): while the Urdu greeting audio plays,
       Meter Dost is in the "responding" state -- mouth-talk ellipse
       animates open/close (CSS @keyframes talk), head bobs, arms
       gesture. Audio end / pause / error / chat close returns him to
       idle so the mouth stops exactly with the voice. */
    var speakingTimer = null;
    function setSpeakingMouth(on) {
        if (!meterEl) return;
        if (on) {
            meterEl.setAttribute("data-state", "responding");
            /* assistant.js tap handler settles responding->idle after
               2.6s; re-assert while audio is actually playing so the
               mouth keeps moving for the whole greeting. */
            if (!speakingTimer) {
                speakingTimer = setInterval(function () {
                    if (greetingAudio && !greetingAudio.paused && !greetingAudio.ended) {
                        meterEl.setAttribute("data-state", "responding");
                    } else {
                        setSpeakingMouth(false);
                    }
                }, 500);
            }
        } else {
            if (speakingTimer) { clearInterval(speakingTimer); speakingTimer = null; }
            if (meterEl.getAttribute("data-state") === "responding") meterEl.setAttribute("data-state", "idle");
        }
    }

    function stopSpeaking() {
        setSpeakingMouth(false);
        if (greetingAudio) {
            try { greetingAudio.pause(); greetingAudio.currentTime = 0; } catch (e) { /* ignore */ }
        }
        /* Safety: silence any legacy browser TTS still running. */
        try { if ("speechSynthesis" in window) window.speechSynthesis.cancel(); } catch (e) { /* no TTS */ }
    }

    function speakGreeting() {
        stopSpeaking();
        if (!greetingAudio) {
            greetingAudio = new Audio("/audio/meter-dost-greeting-ur.mp3?v=4");
            greetingAudio.preload = "auto";
            greetingAudio.addEventListener("playing", function () { setSpeakingMouth(true); });
            greetingAudio.addEventListener("ended", function () { setSpeakingMouth(false); });
            greetingAudio.addEventListener("pause", function () { setSpeakingMouth(false); });
            greetingAudio.addEventListener("error", function () { setSpeakingMouth(false); });
        }
        try {
            greetingAudio.currentTime = 0;
            var playPromise = greetingAudio.play();
            if (playPromise && playPromise.catch) playPromise.catch(function () { setSpeakingMouth(false); });
        } catch (e) { /* audio unsupported: stay silent, never Hindi fallback */ }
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
        /* Mobile fix (Saad 2026-12-26): touch drag trapped page scroll
           (touch-action:none + pointermove) and the user could not get
           past the hero. Drag is mouse-only now; touch swipes scroll
           the page normally and a tap still opens the chat. */
        if (e.pointerType !== "mouse") return;
        if (e.button !== 0) return;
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
            if (!isDesktop()) {
                placed = false;
                fab.classList.remove("is-placed");
                fab.style.left = ""; fab.style.top = "";
                placeBubble();
                return;
            }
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
    /* Phones: greeting bubble auto-hides after 7s so it does not sit
       over checker/history content while scrolling (Saad 2026-12-24).
       Avatar stays; bubble returns next visit unless crossed out. */
    if (bubble && window.matchMedia("(max-width: 1023px)").matches) {
        setTimeout(function () { bubble.classList.add("is-hidden"); }, 7000);
    }

    /* Restore the dropped spot (desktop only — on mobile the launcher
       stays in its fixed corner so the bubble position is stable). */
    if (isDesktop() && loadPos()) placeBubble();
})();
