/* iWAPDA Bills — floating Meter Dost widget (every page except
   /assistant). The chat itself is assistant.js (same backend, same
   localStorage conversation key as the /assistant page); this file only
   owns open / close. The floating character is _MeterDost's #meterTap
   button — assistant.js also wiggles it on tap, which is harmless. */
(function () {
    "use strict";

    var widget = document.getElementById("assistantWidget");
    if (!widget) return;
    var panel = document.getElementById("assistantWidgetPanel");
    var closeBtn = document.getElementById("assistantWidgetClose");
    var fabBtn = document.getElementById("meterTap");
    var input = document.getElementById("assistantInput");
    if (!panel || !fabBtn) return;

    function isOpen() { return panel.classList.contains("is-open"); }

    function open() {
        panel.classList.add("is-open");
        panel.setAttribute("aria-hidden", "false");
        fabBtn.setAttribute("aria-expanded", "true");
        /* Desktop only: focus the input. On mobile the keyboard would
           pop up uninvited, so the user taps the field instead. */
        if (window.matchMedia("(min-width: 1024px)").matches && input) input.focus();
    }

    function close() {
        panel.classList.remove("is-open");
        panel.setAttribute("aria-hidden", "true");
        fabBtn.setAttribute("aria-expanded", "false");
    }

    fabBtn.setAttribute("aria-expanded", "false");
    fabBtn.setAttribute("aria-controls", "assistantWidgetPanel");
    fabBtn.addEventListener("click", function () {
        if (isOpen()) close(); else open();
    });
    if (closeBtn) closeBtn.addEventListener("click", close);
    document.addEventListener("keydown", function (e) {
        if (e.key === "Escape" && isOpen()) close();
    });
})();
