/* Apna Bills — bill checker (v4).
   Modular ES6+ vanilla JavaScript, zero jQuery. Drives the shared
   _BillChecker form by id: input auto-formatting, DISCO auto-detect,
   localStorage saved bills, company sync, loading state, and the
   reference-guide modal. No-ops on pages without the form (the file
   loads site-wide from _Layout).
   Two-field form (spec 2026-12-08): Distribution Company + Reference
   Number only — no tabs, no District field, no checkboxes. Region is
   derived from the selected company's Regions (syncRegion) and posted
   through the hidden #Region input.
   Single clean dropdown (spec 2026-12-09): the custom button +
   listbox is the ONLY selector — the binding source of truth is the
   hidden #Company input, synced from the custom options (which carry
   data-region / data-regions / data-pitc). The U/R choice is visible
   radio pills beside the number input (default U); the backend still
   tries R automatically when U fails. */
(() => {
    const form = document.getElementById("bill-form");
    if (!form) {
        return;
    }

    const regionInput = document.getElementById("Region");
    const companyInput = document.getElementById("Company");
    const searchByInput = document.getElementById("SearchBy");
    const numberInput = document.getElementById("Number");
    const keNote = document.getElementById("ke-note");
    const pitcFields = document.getElementById("pitc-fields");
    const ruPills = document.getElementById("ru-pills");
    const numberLabel = document.getElementById("number-label");
    const discoHint = document.getElementById("disco-hint");
    const submitBtn = document.getElementById("open-bill");
    const submitLabel = document.getElementById("submit-label");
    const recentBar = document.getElementById("recent-bar");
    const recentChips = document.getElementById("recent-chips");
    const loader = document.getElementById("bill-loader");
    const loaderBar = document.getElementById("bill-loader-bar");
    const loaderSteps = document.getElementById("bill-loader-steps");
    const recentEmpty = document.getElementById("recent-empty");

    /* Custom provider dropdown (themed button + listbox). The native
       <select> stays the value source of truth; this mirrors it. */
    const customWrap = document.getElementById("company-select");
    const customButton = document.getElementById("company-select-button");
    const customValue = document.getElementById("company-select-value");
    const customList = document.getElementById("company-select-list");
    const customOptions = customList
        ? Array.from(customList.querySelectorAll(".company-select__option"))
        : [];

    let recentOpened = false;

    const modal = document.getElementById("ref-help-modal");
    const openHelp = document.getElementById("ref-help-open");
    const closeHelp = document.getElementById("ref-help-close");
    const dismissHelp = document.getElementById("ref-help-dismiss");
    let lastHelpFocus = null;

    const STORAGE_KEY = "iwapda.recent";
    const MAX_RECENT = 6;
    const MAX_DIGITS = 14; // Default mainland reference length; each
    // provider option carries its own data-digits (AJKED 18, KE 13).

    const digitCount = (value) => String(value || "").replace(/\D/g, "").length;
    const digitsOnly = (value) => String(value || "").replace(/\D/g, "");

    /* -- Input auto-formatting + DISCO auto-detect ---------------------- */

    /* Display grouping for the 14-digit reference: 2-5-7 ("14 15112
       3456789"). The submitted value is always bare digits — spaces
       are stripped before submit. K-Electric's 13-digit account
       number is shown ungrouped. Caret is kept by counting the
       digits before it, so typing or deleting mid-number behaves. */
    const formatNumber = (digits) => {
        if (maxDigits() !== 14) {
            return digits;
        }
        const parts = [];
        if (digits.length > 0) parts.push(digits.slice(0, 2));
        if (digits.length > 2) parts.push(digits.slice(2, 7));
        if (digits.length > 7) parts.push(digits.slice(7, 14));
        return parts.join(" ");
    };

    const applyNumberFormat = () => {
        if (!numberInput) {
            return;
        }
        const raw = numberInput.value;
        const caret = numberInput.selectionStart ?? raw.length;
        const digitsBeforeCaret = digitsOnly(raw.slice(0, caret)).length;
        const clean = digitsOnly(raw).slice(0, maxDigits());
        const formatted = formatNumber(clean);
        numberInput.value = formatted;
        /* Restore the caret after the same count of digits. */
        let seen = 0;
        let pos = formatted.length;
        for (let i = 0; i < formatted.length; i++) {
            if (/\d/.test(formatted[i])) {
                seen++;
            }
            if (seen === digitsBeforeCaret) {
                pos = i + 1;
                break;
            }
        }
        try {
            numberInput.setSelectionRange(pos, pos);
        } catch {
            /* Non-text inputs ignore caret placement — safe to skip. */
        }
        maybeAutoDetect();
    };

    if (numberInput) {
        numberInput.addEventListener("input", applyNumberFormat);
        numberInput.addEventListener("paste", (event) => {
            const text = (event.clipboardData || window.clipboardData || {}).getData?.("text") || "";
            if (!text) {
                return;
            }
            event.preventDefault();
            const clean = digitsOnly(text).slice(0, maxDigits());
            const start = numberInput.selectionStart ?? numberInput.value.length;
            const end = numberInput.selectionEnd ?? numberInput.value.length;
            const next = (digitsOnly(numberInput.value.slice(0, start)) + clean + digitsOnly(numberInput.value.slice(end))).slice(0, maxDigits());
            numberInput.value = formatNumber(next);
            maybeAutoDetect();
        });
    }

    /* Auto-detect DISCO from the first 2 digits (batch code).
       Ranges are from a published third-party reference (techlo.pk);
       they are NOT PITC-official. Only LESCO "04" is proven by a real
       bill on this site (04115111184500). Detection only fills an
       EMPTY selector, shows a hint, and any manual pick wins for the
       rest of that entry — a wrong guess is one tap to fix, never a
       silent misroute. Add a range here only with a verified real bill. */
    const DISCO_PREFIXES = [
        { from: 1, to: 8, code: "lesco" },
        { from: 21, to: 29, code: "fesco" },
        { from: 41, to: 49, code: "mepco" }
    ];

    let autoDetectOff = false;

    function detectDisco(digits) {
        if (digits.length < 2) {
            return null;
        }
        const batch = parseInt(digits.slice(0, 2), 10);
        if (Number.isNaN(batch)) {
            return null;
        }
        const hit = DISCO_PREFIXES.find((r) => batch >= r.from && batch <= r.to);
        return hit ? hit.code : null;
    }

    function maybeAutoDetect() {
        if (!numberInput || !companyInput || autoDetectOff) {
            return;
        }
        /* Never override a choice the user (or a DISCO landing page)
           already made — detection only fills an empty selector. */
        if (companyInput.value) {
            return;
        }
        const code = detectDisco(digitsOnly(numberInput.value));
        if (!code) {
            return;
        }
        companyInput.value = code;
        autoDetectOff = false;
        companyInput.dispatchEvent(new Event("change", { bubbles: true }));
        const option = selectedOption();
        const name = option ? (option.dataset.short || option.textContent.trim()) : code.toUpperCase();
        if (discoHint) {
            discoHint.textContent = "Auto-detected: " + name + " — change it above if this is wrong.";
            discoHint.hidden = false;
        }
    }

    /* -- Company sync (region, K-Electric note, submit label) ------------ */

    /* The custom listbox options are the single source of truth for
       company data (data-value / data-region / data-regions /
       data-pitc / data-short). The hidden #Company input is the
       posted value; this returns its matching option, or null. */
    function selectedOption() {
        if (!companyInput) {
            return null;
        }
        const code = (companyInput.value || "").toLowerCase();
        if (!code) {
            return null;
        }
        return customOptions.find((li) => (li.dataset.value || "").toLowerCase() === code) || null;
    }

    function isKeSelected() {
        const option = selectedOption();
        return !!option && option.dataset.pitc !== "true";
    }

    /* Generic provider format: digit length/label/U-R come from the
       selected option's data attributes (server BillProviderConfig). */
    function maxDigits() {
        const option = selectedOption();
        const digits = option ? parseInt(option.dataset.digits || "", 10) : NaN;
        return Number.isFinite(digits) && digits > 0 ? digits : MAX_DIGITS;
    }

    function syncCompany() {
        const option = selectedOption();
        const code = option && option.dataset.value ? option.dataset.value : "";
        const isPitc = !code || (option && option.dataset.pitc === "true");

        /* Region is owned by syncRegion() now: it keeps the current
           region when it is still valid for that company, and otherwise
           falls back to Regions[0], writing into the hidden #Region
           input. The controller validates Region against
           company.Regions and also defaults to Regions[0]. */
        syncRegion();
        if (keNote) {
            keNote.hidden = isPitc;
        }
        if (pitcFields) {
            pitcFields.hidden = false;
        }
        /* K-Electric (spec 2026-12-09): the same input becomes the
           13-digit account-number field — label + placeholder swap,
           U/R toggle hides, maxlength drops to 13. The user never
           leaves the form for a separate flow. */
        if (numberLabel) {
            numberLabel.textContent = option && option.dataset.numberLabel
                ? option.dataset.numberLabel
                : (form.dataset.labelNumber || "Enter 14-Digit Reference Number");
        }
        const numberHelp = document.getElementById("number-help");
        if (numberHelp && option && option.dataset.numberHint) {
            numberHelp.textContent = option.dataset.numberHint;
        }
        if (numberInput) {
            numberInput.placeholder = !code || isPitc
                ? (maxDigits() === 14 ? (numberInput.dataset.placeholderRefno || "") : (option.dataset.numberLabel || ""))
                : (form.dataset.placeholderKeNumber || "Enter 13-Digit K-Electric Account Number");
            numberInput.maxLength = maxDigits() + 2; /* +2 for grouping spaces */
            /* Re-format what is already typed for the new mode. */
            if (numberInput.value) {
                numberInput.value = formatNumber(digitsOnly(numberInput.value).slice(0, maxDigits()));
            }
        }
        if (ruPills) {
            ruPills.hidden = !!code && option.dataset.usesRu !== "true";
        }
        if (submitBtn && submitLabel) {
            /* Standard DISCO design (Saad 2026-12-24): the submit button
               keeps the same "Check Bill" label for K-Electric too — no
               separate Open K-Electric button/note in the checker. */
            submitLabel.textContent = form.dataset.labelCheck || "Check Duplicate Bill";
        }
        syncCustomSelect();
    }

    /* -- Custom provider dropdown (themed replacement for the native
       <select>'s visible rendering) ---------------------------------- */

    /* Mirrors the select's current value onto the custom button + options.
       Called from syncCompany(), so every selection path (custom list,
       chips, recent searches, DISCO preselect, language change) flows
       through this one place. When nothing is chosen the button keeps
       whatever placeholder text i18n.js put there — never overwrite it
       with English here. */
    function syncCustomSelect() {
        if (!customButton || !customValue || !companyInput) {
            return;
        }
        const option = selectedOption();
        const code = option && option.dataset.value ? option.dataset.value : "";
        customOptions.forEach((li) => {
            const on = !!code && li.dataset.value.toLowerCase() === code.toLowerCase();
            li.setAttribute("aria-selected", on ? "true" : "false");
        });
        if (code && option) {
            customValue.textContent = option.textContent.trim();
            customButton.classList.remove("is-placeholder");
        } else {
            customButton.classList.add("is-placeholder");
        }
    }

    let customOpen = false;
    let customActive = -1;
    let customHideTimer = null;

    /* Shared dimmed backdrop for the mobile bottom sheets (created once,
       reused by the company dropdown and by the generic themed selects
       in site.js, which looks the same element up by id). Only shown
       at <=860px; desktop anchored panels never use it. */
    function dropdownBackdrop() {
        let el = document.getElementById("dropdown-backdrop");
        if (!el) {
            el = document.createElement("div");
            el.id = "dropdown-backdrop";
            el.className = "dropdown-backdrop";
            el.setAttribute("aria-hidden", "true");
            document.body.appendChild(el);
            el.addEventListener("click", () => {
                closeCustomSelect();
            });
        }
        return el;
    }

    function syncDropdownBackdrop() {
        const anyOpen =
            customOpen ||
            !!document.querySelector(".themed-select__panel.is-open");
        const mobile = window.matchMedia("(max-width: 860px)").matches;
        dropdownBackdrop().classList.toggle("is-open", anyOpen && mobile);
    }

    function setCustomActive(index, { focus = false } = {}) {
        if (customOptions.length === 0) {
            return;
        }
        customActive = (index + customOptions.length) % customOptions.length;
        customOptions.forEach((li, i) => {
            const on = i === customActive;
            li.classList.toggle("is-active", on);
            li.tabIndex = on ? 0 : -1;
            if (on && focus) {
                li.focus();
            }
        });
    }

    function openCustomSelect({ focusList = false } = {}) {
        if (!customWrap || !customButton || !customList || customOpen) {
            return;
        }
        customOpen = true;
        clearTimeout(customHideTimer);
        customList.hidden = false;
        /* A frame after un-hiding so the transform/opacity transition
           in site.css can run (200ms ease). */
        requestAnimationFrame(() => customList.classList.add("is-open"));
        customButton.classList.add("is-open");
        customButton.setAttribute("aria-expanded", "true");
        const selected = customOptions.findIndex(
            (li) => li.getAttribute("aria-selected") === "true"
        );
        setCustomActive(selected >= 0 ? selected : 0, { focus: focusList });
        syncDropdownBackdrop();
    }

    function closeCustomSelect({ focusButton = false } = {}) {
        if (!customWrap || !customButton || !customList || !customOpen) {
            return;
        }
        customOpen = false;
        customList.classList.remove("is-open");
        customButton.classList.remove("is-open");
        customButton.setAttribute("aria-expanded", "false");
        customOptions.forEach((li) => li.classList.remove("is-active"));
        /* Re-hide only after the 200ms close transition finishes; the
           flag guard covers reopening mid-transition. */
        clearTimeout(customHideTimer);
        customHideTimer = setTimeout(() => {
            if (!customOpen) {
                customList.hidden = true;
            }
        }, 200);
        syncDropdownBackdrop();
        if (focusButton) {
            customButton.focus();
        }
    }

    function pickCustomOption(li) {
        if (!companyInput || !li) {
            return;
        }
        /* A manual pick always wins over auto-detect for this entry. */
        autoDetectOff = true;
        if (discoHint) {
            discoHint.hidden = true;
        }
        companyInput.value = li.dataset.value;
        companyInput.dispatchEvent(new Event("change", { bubbles: true }));
        closeCustomSelect({ focusButton: true });
    }

    if (customButton && customList) {
        customButton.addEventListener("click", () => {
            if (customOpen) {
                closeCustomSelect();
            } else {
                openCustomSelect();
            }
        });
        customButton.addEventListener("keydown", (event) => {
            if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                openCustomSelect({ focusList: true });
                if (event.key === "ArrowUp") {
                    setCustomActive(customOptions.length - 1, { focus: true });
                }
            } else if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                if (customOpen) {
                    closeCustomSelect();
                } else {
                    openCustomSelect();
                }
            } else if (event.key === "Escape" && customOpen) {
                event.preventDefault();
                closeCustomSelect();
            }
        });
        customList.addEventListener("keydown", (event) => {
            if (event.key === "ArrowDown") {
                event.preventDefault();
                setCustomActive(customActive + 1, { focus: true });
            } else if (event.key === "ArrowUp") {
                event.preventDefault();
                setCustomActive(customActive - 1, { focus: true });
            } else if (event.key === "Home") {
                event.preventDefault();
                setCustomActive(0, { focus: true });
            } else if (event.key === "End") {
                event.preventDefault();
                setCustomActive(customOptions.length - 1, { focus: true });
            } else if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                pickCustomOption(customOptions[customActive]);
            } else if (event.key === "Escape") {
                event.preventDefault();
                closeCustomSelect({ focusButton: true });
            } else if (event.key === "Tab") {
                closeCustomSelect();
            }
        });
        customOptions.forEach((li) => {
            li.addEventListener("click", () => pickCustomOption(li));
            li.addEventListener("mousemove", () => {
                /* Hover follows the mouse so keyboard + mouse stay in sync. */
                setCustomActive(customOptions.indexOf(li));
            });
        });
        document.addEventListener("click", (event) => {
            if (customOpen && customWrap && !customWrap.contains(event.target)) {
                closeCustomSelect();
            }
        });
    }

    /* -- Region (derived, no visible field) ---------------------------- */

    /* The selected company's regions, from the hidden select option's
       data-regions JSON (falls back to the single data-region). */
    function parseRegions(option) {
        if (!option) {
            return [];
        }
        if (option.dataset.regions) {
            try {
                const parsed = JSON.parse(option.dataset.regions);
                if (Array.isArray(parsed)) {
                    return parsed.filter((r) => typeof r === "string" && r);
                }
            } catch {
                /* Malformed JSON — fall through to data-region. */
            }
        }
        return option.dataset.region ? [option.dataset.region] : [];
    }

    /* Keeps the current region when it is still valid for the selected
       company, otherwise falls back to Regions[0], and writes the
       choice into the hidden #Region input. Called from syncCompany(),
       so every company change flows through here. A ?region= deep link
       that is still valid for the chosen company survives. */
    function syncRegion() {
        const regions = parseRegions(selectedOption());
        const current = regionInput ? regionInput.value : "";
        const chosen = regions.includes(current) ? current : (regions[0] || "");
        if (regionInput) {
            regionInput.value = chosen;
        }
    }

    /* Re-read the (possibly translated) dataset labels when the language
       changes — i18n.js swaps form.dataset.* before dispatching. */
    window.addEventListener("iwapda:lang-changed", syncCompany);

    if (companyInput) {
        companyInput.addEventListener("change", syncCompany);
    }

    /* -- Recent searches (localStorage) ----------------------------------- */

    function loadRecent() {
        try {
            const parsed = JSON.parse(localStorage.getItem(STORAGE_KEY) || "[]");
            return Array.isArray(parsed) ? parsed : [];
        } catch {
            return [];
        }
    }

    function storeRecent(entries) {
        try {
            localStorage.setItem(STORAGE_KEY, JSON.stringify(entries.slice(0, MAX_RECENT)));
        } catch {
            /* Storage full or unavailable — recent searches are best-effort. */
        }
    }

    /* Ru is visible radio pills now (spec 2026-12-09): read/write the
       CHECKED radio. The backend tries R automatically when U fails. */
    function ruValue() {
        const checked = form.querySelector('input[name="Ru"]:checked');
        return checked && checked.value === "R" ? "R" : "U";
    }

    function setRu(value) {
        const target = form.querySelector('input[name="Ru"][value="' + (value === "R" ? "R" : "U") + '"]');
        if (target) {
            target.checked = true;
        }
    }

    /* Every checked bill is kept as a recent entry (unnamed) so
       History is never empty. Entries are {number, ru, disco, searchBy,
       name, ts} — older entries named earlier (Home, Shop, Office)
       keep their names. Re-saving a bill that already has a name keeps
       that name — submitting from a named chip must never wipe its
       label. (The name/save row was removed 2026-12-09 on Saad's
       instruction, so no new names can be added.) */
    function saveRecent(name) {
        if (!numberInput || !companyInput) {
            return;
        }
        const number = digitsOnly(numberInput.value);
        if (!number || !companyInput.value) {
            return;
        }
        const existing = loadRecent().find(
            (item) => item.number === number && item.disco === companyInput.value
        );
        const entry = {
            number,
            ru: ruValue(),
            disco: companyInput.value,
            searchBy: searchByInput ? searchByInput.value : "refno",
            name: (name || "").trim() || (existing && existing.name) || "",
            ts: Date.now()
        };
        const entries = loadRecent().filter(
            (item) => !(item.number === entry.number && item.disco === entry.disco)
        );
        entries.unshift(entry);
        storeRecent(entries);
        renderRecent();
    }

    function discoShort(code) {
        const option = customOptions.find(
            (li) => (li.dataset.value || "").toLowerCase() === String(code || "").toLowerCase()
        );
        return option ? (option.dataset.short || option.dataset.value || code) : (code || "");
    }

    function renderRecent() {
        if (!recentBar || !recentChips) {
            return;
        }
        const entries = loadRecent();
        recentChips.innerHTML = "";
        if (entries.length === 0) {
            /* No recents: stay hidden unless the History tab explicitly
               opened the bar — then show the label + empty state. */
            if (recentOpened) {
                recentBar.hidden = false;
                if (recentEmpty) {
                    recentEmpty.hidden = false;
                }
            } else {
                recentBar.hidden = true;
            }
            return;
        }
        recentBar.hidden = false;
        if (recentEmpty) {
            recentEmpty.hidden = true;
        }
        entries.forEach((entry, index) => {
            const chip = document.createElement("button");
            chip.type = "button";
            chip.className = "recent-chip";
            chip.title = "Check this bill now";

            const clock = document.createElementNS("http://www.w3.org/2000/svg", "svg");
            clock.setAttribute("viewBox", "0 0 24 24");
            clock.setAttribute("width", "14");
            clock.setAttribute("height", "14");
            clock.setAttribute("aria-hidden", "true");
            clock.innerHTML = '<path fill="currentColor" d="M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20zm1 10.6 4 2.4-1 1.6-5-3V7h2v5.6z"/>';
            chip.appendChild(clock);

            /* Named chip: "Home — 14151123456789 (LESCO)". Unnamed:
               "14151123456789 (U) (LESCO)". */
            const label = entry.name
                ? entry.name + " — " + entry.number + " (" + discoShort(entry.disco) + ")"
                : entry.number + " (" + (entry.ru || "U") + ") (" + discoShort(entry.disco) + ")";
            const labelSpan = document.createElement("span");
            labelSpan.className = "recent-chip__label";
            labelSpan.textContent = label;
            chip.appendChild(labelSpan);

            const remove = document.createElement("span");
            remove.className = "recent-chip__remove";
            remove.setAttribute("role", "button");
            remove.setAttribute("aria-label", "Remove this saved bill");
            remove.setAttribute("tabindex", "0");
            /* SVG cross, grid-centred — the × glyph sat off-centre
               (worse in Urdu/Nastaliq line-height). */
            remove.innerHTML = '<svg viewBox="0 0 24 24" width="12" height="12" aria-hidden="true" focusable="false"><path fill="currentColor" d="M19 6.4 17.6 5 12 10.6 6.4 5 5 6.4 10.6 12 5 17.6 6.4 19 12 13.4 17.6 19 19 17.6 13.4 12z"/></svg>';
            const drop = (event) => {
                event.stopPropagation();
                const next = loadRecent().filter((_, i) => i !== index);
                storeRecent(next);
                renderRecent();
            };
            remove.addEventListener("click", drop);
            remove.addEventListener("keydown", (event) => {
                if (event.key === "Enter" || event.key === " ") {
                    event.preventDefault();
                    drop(event);
                }
            });
            chip.appendChild(remove);

            /* One click fills the form AND checks the bill at once. */
            chip.addEventListener("click", () => {
                if (entry.disco && companyInput) {
                    companyInput.value = entry.disco;
                    autoDetectOff = true;
                    if (discoHint) {
                        discoHint.hidden = true;
                    }
                    syncCompany();
                }
                if (numberInput) {
                    numberInput.value = formatNumber(digitsOnly(entry.number).slice(0, maxDigits()));
                }
                setRu(entry.ru || "U");
                form.scrollIntoView({ behavior: "smooth", block: "start" });
                form.requestSubmit();
            });
            recentChips.appendChild(chip);
        });
    }

    /* -- Bill-check loader overlay (Sample 1) --------------------------- */

    /* Timed status steps for the 10–20s server wait. They describe the
       known phases (connect to fetch to format) on a timer — the POST
       navigates away when the server answers, so these are not live
       server progress. Timers are cleared on hide/pageshow. */
    let loaderTimers = [];

    function showLoader() {
        if (loader) {
            var gif = loader.querySelector(".bill-loader__gif");
            if (gif && !gif.src && gif.dataset.src) gif.src = gif.dataset.src;
            loader.hidden = false;
        }
        if (loaderBar) {
            loaderBar.style.transition = "none";
            loaderBar.style.width = "4%";
            /* A frame later so the width transition can run. */
            requestAnimationFrame(() => requestAnimationFrame(() => {
                if (!loaderBar) {
                    return;
                }
                loaderBar.style.transition = "width 18s linear";
                loaderBar.style.width = "92%";
            }));
        }
        setLoaderStep(0);
        loaderTimers.push(setTimeout(() => setLoaderStep(1), 5000));
        loaderTimers.push(setTimeout(() => setLoaderStep(2), 11000));
    }

    function setLoaderStep(index) {
        if (!loaderSteps) {
            return;
        }
        loaderSteps.querySelectorAll("li").forEach((li) => {
            const step = parseInt(li.dataset.step || "0", 10);
            li.classList.toggle("is-on", step === index);
            li.classList.toggle("is-done", step < index);
        });
    }

    function hideLoader() {
        loaderTimers.forEach((t) => clearTimeout(t));
        loaderTimers = [];
        if (loaderBar) {
            loaderBar.style.transition = "none";
            loaderBar.style.width = "4%";
        }
        setLoaderStep(0);
        if (loader) {
            loader.hidden = true;
        }
    }

    /* -- Validation + submit ---------------------------------------------- */

    function ensureAlert(message) {
        let alertBox = form.querySelector(".alert");
        if (!alertBox) {
            alertBox = document.createElement("div");
            alertBox.className = "alert";
            alertBox.setAttribute("role", "alert");
            const head = form.querySelector(".bill-tool__head");
            if (head && head.nextSibling) {
                form.insertBefore(alertBox, head.nextSibling);
            } else {
                form.prepend(alertBox);
            }
        }
        alertBox.textContent = message;
        alertBox.hidden = false;
        return alertBox;
    }

    form.addEventListener("submit", (event) => {
        const option = selectedOption();
        const code = option && option.dataset.value ? option.dataset.value : "";
        if (!code) {
            event.preventDefault();
            ensureAlert(form.dataset.msgNocompany || "Select a distribution company first.");
            /* The company field is a custom button now — focus it so the
               user sees where to act. */
            if (customButton) {
                customButton.focus();
            }
            return;
        }

        /* K-Electric: the same form collects the 13-digit account
           number — validate it here (the server validates again). No
           loader: the guidance page renders at once, there is no
           10–20s PITC fetch for KE. */
        if (option.dataset.pitc !== "true") {
            const digits = digitCount(numberInput ? numberInput.value : "");
            if (digits !== maxDigits()) {
                event.preventDefault();
                ensureAlert(form.dataset.msgKenumber || "Enter the 13-digit K-Electric account number.");
                if (numberInput) {
                    numberInput.focus();
                }
                return;
            }
            if (numberInput) {
                numberInput.value = digitsOnly(numberInput.value);
            }
            saveRecent();
            return;
        }

        const digits = digitCount(numberInput ? numberInput.value : "");
        if (digits !== maxDigits()) {
            event.preventDefault();
            ensureAlert("Enter the " + maxDigits() + "-digit reference number.");
            if (numberInput) {
                numberInput.focus();
            }
            return;
        }

        /* Strip the display spaces: the server gets bare digits. */
        if (numberInput) {
            numberInput.value = digitsOnly(numberInput.value);
        }
        saveRecent();
        /* Valid submit: show the Sample 1 overlay and lock the button
           against double-submit. This REPLACES the old loading state
           (button spinner + "Fetching live bill..." label) — the
           overlay is the only loader now. The POST navigation hides
           it again; pageshow below covers coming back. */
        showLoader();
        if (submitBtn) {
            submitBtn.disabled = true;
        }
    });

    /* A back-navigation can restore this page from the bfcache with
       the overlay still showing and the button disabled — clear both.
       Also fires on first load, where both are already in that state. */
    window.addEventListener("pageshow", () => {
        hideLoader();
        if (submitBtn) {
            submitBtn.disabled = false;
        }
    });

    /* -- Reference-guide modal -------------------------------------------- */

    function openModal() {
        if (!modal) {
            return;
        }
        lastHelpFocus = document.activeElement;
        if (typeof modal.showModal === "function") {
            modal.showModal();
        } else {
            modal.setAttribute("open", "");
        }
        const focusTarget = closeHelp || dismissHelp;
        if (focusTarget) {
            focusTarget.focus();
        }
    }

    function closeModal() {
        if (!modal) {
            return;
        }
        if (typeof modal.close === "function") {
            modal.close();
        } else {
            modal.removeAttribute("open");
        }
        if (lastHelpFocus && typeof lastHelpFocus.focus === "function") {
            lastHelpFocus.focus();
        }
    }

    if (openHelp) {
        openHelp.addEventListener("click", openModal);
    }
    if (closeHelp) {
        closeHelp.addEventListener("click", closeModal);
    }
    if (dismissHelp) {
        dismissHelp.addEventListener("click", closeModal);
    }
    if (modal) {
        modal.addEventListener("click", (event) => {
            if (event.target === modal) {
                closeModal();
            }
        });
        modal.addEventListener("cancel", (event) => {
            event.preventDefault();
            closeModal();
        });
    }

    /* -- History tab (mobile tab bar): scroll to the checker and expand
       the recent-searches bar. There is no /history route by design. -- */

    function openRecent() {
        recentOpened = true;
        renderRecent();
        form.scrollIntoView({ behavior: "smooth", block: "start" });
    }

    window.addEventListener("iwapda:open-recent", openRecent);
    window.addEventListener("hashchange", () => {
        if (window.location.hash === "#history") {
            openRecent();
        }
    });

    /* -- Deep links (?company= & ?region=, #bill-form, #history) ---------- */

    (() => {
        const params = new URLSearchParams(window.location.search);
        const company = (params.get("company") || "").toLowerCase();
        if (company && companyInput) {
            const match = customOptions.find(
                (li) => (li.dataset.value || "").toLowerCase() === company
            );
            if (match) {
                /* A deep link is a deliberate preselect: manual choice,
                   never auto-detected over. */
                autoDetectOff = true;
                companyInput.value = match.dataset.value;
            }
        }
        const region = params.get("region");
        if (region && regionInput) {
            regionInput.value = region;
        }
        if (window.location.hash === "#bill-form" || company) {
            form.scrollIntoView({ behavior: "smooth", block: "start" });
        }
        if (window.location.hash === "#history") {
            openRecent();
        }
    })();

    syncCompany();
    renderRecent();
})();

/* History tab clicks (mobile tab bar, rendered by _Layout on every page).
   On a page that already has the checker, intercept and expand recents
   in place; on other pages the link's href (/#history) navigates home,
   where the checker above handles the #history hash. */
document.addEventListener("click", (event) => {
    const link = event.target.closest("[data-open-recent]");
    if (!link || !document.getElementById("bill-form")) {
        return;
    }
    event.preventDefault();
    window.dispatchEvent(new CustomEvent("iwapda:open-recent"));
});
