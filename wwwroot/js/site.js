/* iWAPDA Bills — site-wide helpers (v5).
   The bill checker form is driven by bill-checker.js; this file owns
   the DISCO hub region filter on the homepage plus ONE generic
   initializer that wires every [data-themed-select] (Addendum
   2026-12-08: every <select> on the site is a themed custom dropdown,
   never the plain native list). The hidden native <select> ALWAYS
   stays the form's binding source of truth — the custom control only
   presents it. */
(() => {
    // Region filter + instant city search for the DISCO hub on the
    // homepage. The two compose: a card shows only when it matches
    // the active region AND the city query. The query matches the
    // card's own data — coverage cities (data-cities), company name
    // (data-name) and regions — so no city map is invented.
    const filterChips = Array.from(document.querySelectorAll("[data-filter]"));
    const discoCards = Array.from(document.querySelectorAll("#disco-grid .disco-card"));
    const citySearch = document.getElementById("disco-city-search");
    const cityEmpty = document.getElementById("disco-search-empty");
    if (filterChips.length > 0 && discoCards.length > 0) {
        let activeRegion = "all";
        let cityQuery = "";
        const applyDiscoFilters = () => {
            let visible = 0;
            discoCards.forEach((card) => {
                const regions = (card.getAttribute("data-regions") || "").split("|");
                const regionOk = activeRegion === "all" || regions.indexOf(activeRegion) > -1;
                const haystack = ((card.getAttribute("data-cities") || "") + " " +
                    (card.getAttribute("data-name") || "") + " " +
                    (card.getAttribute("data-regions") || "").replaceAll("|", " ")).toLowerCase();
                const cityOk = cityQuery === "" || haystack.indexOf(cityQuery) > -1;
                const show = regionOk && cityOk;
                card.classList.toggle("is-hidden", !show);
                if (show) {
                    visible++;
                }
            });
            if (cityEmpty) {
                cityEmpty.hidden = visible !== 0;
            }
        };
        filterChips.forEach((chip) => {
            chip.addEventListener("click", () => {
                filterChips.forEach((c) => c.classList.remove("is-on"));
                chip.classList.add("is-on");
                activeRegion = chip.getAttribute("data-filter") || "all";
                applyDiscoFilters();
            });
        });
        if (citySearch) {
            citySearch.addEventListener("input", () => {
                cityQuery = (citySearch.value || "").trim().toLowerCase();
                applyDiscoFilters();
            });
        }
    }

    /* -- Shared mobile bottom-sheet backdrop ------------------------------
       One element (#dropdown-backdrop), created on first use and reused
       by the generic themed selects here and by the checker's
       company/district dropdowns in bill-checker.js (same id lookup).
       Only shown at <=860px; desktop anchored panels never use it. */
    function dropdownBackdrop() {
        let el = document.getElementById("dropdown-backdrop");
        if (!el) {
            el = document.createElement("div");
            el.id = "dropdown-backdrop";
            el.className = "dropdown-backdrop";
            el.setAttribute("aria-hidden", "true");
            document.body.appendChild(el);
            el.addEventListener("click", () => {
                document.querySelectorAll(".themed-select__panel.is-open").forEach((panel) => {
                    const root = panel.closest("[data-themed-select]");
                    if (root && root._themedSelectClose) {
                        root._themedSelectClose();
                    }
                });
            });
        }
        return el;
    }

    function syncDropdownBackdrop() {
        const anyOpen = !!document.querySelector(
            ".themed-select__panel.is-open, .company-select__list.is-open"
        );
        const mobile = window.matchMedia("(max-width: 860px)").matches;
        dropdownBackdrop().classList.toggle("is-open", anyOpen && mobile);
    }

    /* -- Generic themed select ---------------------------------------------
       Markup (pages agent): <div class="themed-select" data-themed-select
       data-native="#IdOfNativeSelect"> containing a
       <button class="themed-select__button" aria-haspopup="listbox"
       aria-expanded="false" aria-controls="{id}-list"> with a
       <span class="themed-select__value" data-themed-value>, a chevron
       svg, and a <div class="themed-select__panel" id="{id}-list"
       role="listbox" hidden> with a <span class="themed-select__handle">
       (mobile grab handle) and a <ul> of
       <li class="themed-select__option" role="option" data-value="…"
       aria-selected="…" tabindex="-1">.
       Behaviour: option click sets the native value + dispatches
       `change`, updates the label + aria-selected, closes;
       outside-click / Escape closes; ArrowUp/Down/Home/End navigate,
       Enter/Space picks, Tab closes; aria-expanded stays correct.
       Motion is transform/opacity only, 200ms ease (site.css). */
    function initThemedSelect(root) {
        const native = root.dataset.native
            ? document.querySelector(root.dataset.native)
            : root.querySelector("select");
        const button = root.querySelector(".themed-select__button");
        const valueEl = root.querySelector("[data-themed-value]");
        const panel = root.querySelector(".themed-select__panel");
        const list = panel ? panel.querySelector("ul") : null;
        if (!native || !button || !panel || !list) {
            return;
        }
        const options = Array.from(list.querySelectorAll(".themed-select__option"));
        let open = false;
        let active = -1;
        let hideTimer = null;

        function syncFromNative() {
            const opt = native.options[native.selectedIndex];
            if (valueEl) {
                valueEl.textContent = opt ? opt.textContent.trim() : "";
            }
            button.classList.toggle("is-placeholder", !native.value);
            options.forEach((li) => {
                li.setAttribute("aria-selected", li.dataset.value === native.value ? "true" : "false");
            });
        }

        function setActive(index, { focus = false } = {}) {
            if (options.length === 0) {
                return;
            }
            active = (index + options.length) % options.length;
            options.forEach((li, i) => {
                const on = i === active;
                li.classList.toggle("is-active", on);
                li.tabIndex = on ? 0 : -1;
                if (on && focus) {
                    li.focus();
                }
            });
        }

        function openPanel({ focusList = false } = {}) {
            if (open) {
                return;
            }
            open = true;
            clearTimeout(hideTimer);
            panel.hidden = false;
            /* A frame after un-hiding so the transform/opacity
               transition in site.css can run (200ms ease). */
            requestAnimationFrame(() => panel.classList.add("is-open"));
            button.classList.add("is-open");
            button.setAttribute("aria-expanded", "true");
            const selected = options.findIndex((li) => li.getAttribute("aria-selected") === "true");
            setActive(selected >= 0 ? selected : 0, { focus: focusList });
            syncDropdownBackdrop();
        }

        function closePanel({ focusButton = false } = {}) {
            if (!open) {
                return;
            }
            open = false;
            panel.classList.remove("is-open");
            button.classList.remove("is-open");
            button.setAttribute("aria-expanded", "false");
            options.forEach((li) => li.classList.remove("is-active"));
            /* Re-hide only after the 200ms close transition finishes;
               the flag guard covers reopening mid-transition. */
            clearTimeout(hideTimer);
            hideTimer = setTimeout(() => {
                if (!open) {
                    panel.hidden = true;
                }
            }, 200);
            syncDropdownBackdrop();
            if (focusButton) {
                button.focus();
            }
        }

        function pickOption(li) {
            if (!li) {
                return;
            }
            native.value = li.dataset.value;
            native.dispatchEvent(new Event("change", { bubbles: true }));
            syncFromNative();
            closePanel({ focusButton: true });
        }

        /* Lets the shared backdrop (created here or by bill-checker.js)
           close this select. */
        root._themedSelectClose = () => closePanel();

        button.addEventListener("click", () => {
            if (open) {
                closePanel();
            } else {
                openPanel();
            }
        });
        button.addEventListener("keydown", (event) => {
            if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                openPanel({ focusList: true });
                if (event.key === "ArrowUp") {
                    setActive(options.length - 1, { focus: true });
                }
            } else if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                if (open) {
                    closePanel();
                } else {
                    openPanel();
                }
            } else if (event.key === "Escape" && open) {
                event.preventDefault();
                closePanel();
            }
        });
        list.addEventListener("keydown", (event) => {
            if (event.key === "ArrowDown") {
                event.preventDefault();
                setActive(active + 1, { focus: true });
            } else if (event.key === "ArrowUp") {
                event.preventDefault();
                setActive(active - 1, { focus: true });
            } else if (event.key === "Home") {
                event.preventDefault();
                setActive(0, { focus: true });
            } else if (event.key === "End") {
                event.preventDefault();
                setActive(options.length - 1, { focus: true });
            } else if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                pickOption(options[active]);
            } else if (event.key === "Escape") {
                event.preventDefault();
                closePanel({ focusButton: true });
            } else if (event.key === "Tab") {
                closePanel();
            }
        });
        options.forEach((li) => {
            li.addEventListener("click", () => pickOption(li));
            li.addEventListener("mousemove", () => {
                /* Hover follows the mouse so keyboard + mouse stay in sync. */
                setActive(options.indexOf(li));
            });
        });
        document.addEventListener("click", (event) => {
            if (open && !root.contains(event.target)) {
                closePanel();
            }
        });
        document.addEventListener("keydown", (event) => {
            if (event.key === "Escape" && open) {
                closePanel();
            }
        });
        /* The native select is the source of truth: if anything else
           changes it (form reset, another script), the label follows. */
        native.addEventListener("change", syncFromNative);

        syncFromNative();
    }

    // FAQ accordions (Saad 2026-12-08): single-open — opening one item
    // closes any other open item in the same list. Clicking the open
    // item closes it (zero open is allowed). Applies to every
    // .faq-list (homepage + /faqs page), which share the same markup.
    document.querySelectorAll(".faq-list").forEach((list) => {
        list.querySelectorAll("details.faq").forEach((item) => {
            item.addEventListener("toggle", () => {
                if (!item.open) return;
                list.querySelectorAll("details.faq[open]").forEach((other) => {
                    if (other !== item) other.open = false;
                });
            });
        });
    });

    document.querySelectorAll("[data-themed-select]").forEach(initThemedSelect);
})();
