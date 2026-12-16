// Admin helpers (Saad 2026-12-12): search/filter boxes (issue 8) and
// character counters (issue 5). Loaded only for the signed-in admin.
// Filtering only hides rows with CSS — hidden inputs still submit, so a
// save after filtering never loses values.
(function () {
    "use strict";

    // -- Character counters -------------------------------------------------
    // Any input/textarea with data-char-limit="60" gets a live counter:
    // grey within the guide length, amber over it, red well over it.
    // It is guidance only, never a hard block.
    document.querySelectorAll("[data-char-limit]").forEach(function (field) {
        var limit = parseInt(field.getAttribute("data-char-limit"), 10);
        if (!limit) return;
        var counter = document.createElement("span");
        counter.className = "char-counter";
        field.insertAdjacentElement("afterend", counter);
        function update() {
            var len = field.value.length;
            counter.textContent = len + " / " + limit + " characters" +
                (len > limit ? " — a bit long, Google may cut it" : "");
            counter.classList.toggle("is-over", len > limit && len <= Math.round(limit * 1.2));
            counter.classList.toggle("is-way-over", len > Math.round(limit * 1.2));
        }
        field.addEventListener("input", update);
        update();
    });

    // -- Search / filter ----------------------------------------------------
    // <input data-filter-target="#selector"> filters the rows inside the
    // target container. Rows are [data-filter-row] elements (or direct
    // children); a row matches when its text (or data-search) contains
    // every word typed. Section headings with data-filter-heading hide
    // when all rows under them are hidden.
    document.querySelectorAll("[data-filter-target]").forEach(function (box) {
        var container = document.querySelector(box.getAttribute("data-filter-target"));
        if (!container) return;
        var rows = Array.prototype.slice.call(
            container.querySelectorAll("[data-filter-row]"));
        if (!rows.length) return;
        var noResult = document.createElement("p");
        noResult.className = "field-hint filter-empty";
        noResult.textContent = "Nothing found — try another word.";
        noResult.hidden = true;
        container.appendChild(noResult);

        box.addEventListener("input", function () {
            var words = box.value.toLowerCase().split(/\s+/).filter(Boolean);
            var visible = 0;
            rows.forEach(function (row) {
                var hay = (row.getAttribute("data-search") || row.textContent || "").toLowerCase();
                var show = words.every(function (w) { return hay.indexOf(w) !== -1; });
                row.hidden = !show;
                if (show) visible++;
            });
            noResult.hidden = visible !== 0;
            // Hide a section heading when every row after it (until the
            // next heading) is hidden.
            var headings = container.querySelectorAll("[data-filter-heading]");
            headings.forEach(function (heading) {
                var anyVisible = false;
                var el = heading.nextElementSibling;
                while (el && !el.hasAttribute("data-filter-heading")) {
                    if (el.hasAttribute("data-filter-row") && !el.hidden) { anyVisible = true; break; }
                    var inner = el.querySelectorAll ? el.querySelectorAll("[data-filter-row]") : [];
                    for (var i = 0; i < inner.length; i++) {
                        if (!inner[i].hidden) { anyVisible = true; break; }
                    }
                    if (anyVisible) break;
                    el = el.nextElementSibling;
                }
                heading.hidden = !anyVisible;
            });
        });
    });
})();

// Admin shell: mobile sidebar + CMS form tabs (Phase 1 rebuild).
(function () {
    "use strict";
    var menuBtn = document.querySelector("[data-admin-menu]");
    var sidebar = document.getElementById("admin-sidebar");
    if (menuBtn && sidebar) {
        menuBtn.addEventListener("click", function () { sidebar.classList.toggle("is-open"); });
    }
    document.querySelectorAll("[data-admin-tabs]").forEach(function (tablist) {
        var tabs = tablist.querySelectorAll("[data-tab]");
        function activate(name) {
            tabs.forEach(function (t) { t.classList.toggle("is-active", t.getAttribute("data-tab") === name); });
            document.querySelectorAll("[data-panel]").forEach(function (panel) {
                panel.hidden = panel.getAttribute("data-panel") !== name;
            });
            // TinyMCE sized itself while hidden; nudge it when shown.
            if (window.tinymce) {
                window.tinymce.editors && Object.values(window.tinymce.editors).forEach(function (ed) {
                    try { ed.execCommand("mceAutoResize"); } catch (e) { /* editor not ready */ }
                });
            }
        }
        tabs.forEach(function (tab) {
            tab.addEventListener("click", function () { activate(tab.getAttribute("data-tab")); });
        });
        if (window.location.hash === "#faqs") activate("faqs-tab");
    });
})();
