/* iWAPDA Bills — bill checker (v3).
   Modular ES6+ vanilla JavaScript, zero jQuery. Drives the shared
   _BillChecker form by id: search-mode toggle, digit counter, input
   sanitisation, localStorage recent searches, company sync, loading
   state, and the reference-guide modal. No-ops on pages without the
   form (the file loads site-wide from _Layout). */
(() => {
    const form = document.getElementById("bill-form");
    if (!form) {
        return;
    }

    const regionInput = document.getElementById("Region");
    const companySelect = document.getElementById("Company");
    const searchByInput = document.getElementById("SearchBy");
    const numberInput = document.getElementById("Number");
    const counter = document.getElementById("digit-counter");
    const ruRow = document.getElementById("ru-row");
    const keNote = document.getElementById("ke-note");
    const pitcFields = document.getElementById("pitc-fields");
    const pitcMeta = document.getElementById("pitc-meta");
    const submitBtn = document.getElementById("open-bill");
    const submitLabel = document.getElementById("submit-label");
    const saveCheckbox = document.getElementById("save-ref");
    const trySampleBtn = document.getElementById("try-sample");
    const recentBar = document.getElementById("recent-bar");
    const recentChips = document.getElementById("recent-chips");
    const loader = document.getElementById("bill-loader");
    const toggle = document.getElementById("search-mode-toggle");
    const toggleBtns = toggle ? Array.from(toggle.querySelectorAll("[data-search-type]")) : [];
    const chips = Array.from(document.querySelectorAll(".disco-chip[data-disco]"));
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
    const SAMPLE_NUMBER = form.dataset.sampleNumber || "14151123456789";

    const digitCount = (value) => String(value || "").replace(/\D/g, "").length;
    const digitsOnly = (value) => String(value || "").replace(/\D/g, "");

    const modeMax = (mode) => (mode === "CustomerId" ? 10 : 14);
    const modeSearchBy = (mode) => (mode === "CustomerId" ? "appno" : "refno");

    function currentMode() {
        return searchByInput && searchByInput.value === "appno" ? "CustomerId" : "ReferenceNo";
    }

    /* -- Digit counter -------------------------------------------------- */

    function updateCounter() {
        if (!numberInput || !counter) {
            return;
        }
        const max = modeMax(currentMode());
        const count = Math.min(digitCount(numberInput.value), max);
        counter.textContent = `${count} / ${max} digits`;
        counter.classList.toggle("is-full", count >= max);
    }

    /* -- Search-mode toggle ---------------------------------------------- */

    function setMode(mode, { truncate = true } = {}) {
        if (!searchByInput || !numberInput) {
            return;
        }
        searchByInput.value = modeSearchBy(mode);
        const max = modeMax(mode);
        numberInput.maxLength = max;
        numberInput.placeholder =
            mode === "CustomerId"
                ? numberInput.dataset.placeholderAppno || "10-digit customer ID"
                : numberInput.dataset.placeholderRefno || "14-digit reference number";
        if (truncate && digitCount(numberInput.value) > max) {
            numberInput.value = digitsOnly(numberInput.value).slice(0, max);
        }
        if (ruRow) {
            ruRow.hidden = mode === "CustomerId";
        }
        toggleBtns.forEach((btn) => {
            const on = btn.dataset.searchType === mode;
            btn.classList.toggle("is-on", on);
            btn.setAttribute("aria-pressed", on ? "true" : "false");
        });
        updateCounter();
    }

    toggleBtns.forEach((btn) => {
        btn.addEventListener("click", () => setMode(btn.dataset.searchType));
    });

    /* -- Input sanitisation ---------------------------------------------- */

    if (numberInput) {
        numberInput.addEventListener("input", () => {
            const max = modeMax(currentMode());
            const clean = digitsOnly(numberInput.value).slice(0, max);
            if (clean !== numberInput.value) {
                numberInput.value = clean;
            }
            updateCounter();
        });
        numberInput.addEventListener("paste", (event) => {
            const text = (event.clipboardData || window.clipboardData || {}).getData?.("text") || "";
            if (!text) {
                return;
            }
            event.preventDefault();
            const max = modeMax(currentMode());
            const clean = digitsOnly(text).slice(0, max);
            const start = numberInput.selectionStart ?? numberInput.value.length;
            const end = numberInput.selectionEnd ?? numberInput.value.length;
            const next = (digitsOnly(numberInput.value.slice(0, start)) + clean + digitsOnly(numberInput.value.slice(end))).slice(0, max);
            numberInput.value = next;
            updateCounter();
        });
    }

    if (trySampleBtn) {
        trySampleBtn.addEventListener("click", () => {
            setMode("ReferenceNo");
            if (numberInput) {
                numberInput.value = SAMPLE_NUMBER;
                updateCounter();
                numberInput.focus();
            }
        });
    }

    /* -- Company sync (region, K-Electric note, submit label) ------------ */

    function selectedOption() {
        if (!companySelect) {
            return null;
        }
        return companySelect.options[companySelect.selectedIndex] || null;
    }

    function syncCompany() {
        const option = selectedOption();
        const code = option && option.value ? option.value : "";
        const isPitc = !code || (option && option.dataset.pitc === "true");

        if (regionInput && option && option.dataset.region) {
            regionInput.value = option.dataset.region;
        }
        if (keNote) {
            keNote.hidden = isPitc;
        }
        if (pitcFields) {
            pitcFields.hidden = !isPitc && !!code;
        }
        if (pitcMeta) {
            pitcMeta.hidden = !isPitc && !!code;
        }
        if (submitBtn && submitLabel) {
            const checkLabel = form.dataset.labelCheck || "Check Duplicate Bill →";
            const keLabel = form.dataset.labelKe || "Open K-Electric";
            submitLabel.textContent = !code || isPitc ? checkLabel : keLabel;
        }
        syncChips();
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
        if (!customButton || !customValue || !companySelect) {
            return;
        }
        const option = selectedOption();
        const code = option && option.value ? option.value : "";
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
        customList.hidden = false;
        customButton.classList.add("is-open");
        customButton.setAttribute("aria-expanded", "true");
        const selected = customOptions.findIndex(
            (li) => li.getAttribute("aria-selected") === "true"
        );
        setCustomActive(selected >= 0 ? selected : 0, { focus: focusList });
    }

    function closeCustomSelect({ focusButton = false } = {}) {
        if (!customWrap || !customButton || !customList || !customOpen) {
            return;
        }
        customOpen = false;
        customList.hidden = true;
        customButton.classList.remove("is-open");
        customButton.setAttribute("aria-expanded", "false");
        customOptions.forEach((li) => li.classList.remove("is-active"));
        if (focusButton) {
            customButton.focus();
        }
    }

    function pickCustomOption(li) {
        if (!companySelect || !li) {
            return;
        }
        companySelect.value = li.dataset.value;
        companySelect.dispatchEvent(new Event("change", { bubbles: true }));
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

    /* Mobile chips mirror the hidden <select>: tapping a chip selects the
       company and dispatches `change`, so syncCompany() stays the single
       behavior owner (KE note, placeholders, maxlength, submit label). */
    function syncChips() {
        if (!companySelect || chips.length === 0) {
            return;
        }
        const code = (companySelect.value || "").toLowerCase();
        chips.forEach((chip) => {
            const on = chip.dataset.disco.toLowerCase() === code;
            chip.classList.toggle("on", on);
            chip.setAttribute("aria-pressed", on ? "true" : "false");
        });
    }

    chips.forEach((chip) => {
        chip.addEventListener("click", () => {
            if (!companySelect) {
                return;
            }
            const match = Array.from(companySelect.options).find(
                (opt) => opt.value.toLowerCase() === chip.dataset.disco.toLowerCase()
            );
            if (!match) {
                return;
            }
            companySelect.value = match.value;
            companySelect.dispatchEvent(new Event("change", { bubbles: true }));
        });
    });

    /* Re-read the (possibly translated) dataset labels when the language
       changes — i18n.js swaps form.dataset.* before dispatching. */
    window.addEventListener("iwapda:lang-changed", syncCompany);

    if (companySelect) {
        companySelect.addEventListener("change", syncCompany);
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

    function ruValue() {
        const checked = form.querySelector('input[name="Ru"]:checked');
        return checked && checked.value === "R" ? "R" : "U";
    }

    function setRu(value) {
        form.querySelectorAll('input[name="Ru"]').forEach((radio) => {
            radio.checked = radio.value === (value === "R" ? "R" : "");
        });
    }

    function saveRecent() {
        if (!saveCheckbox || !saveCheckbox.checked || !numberInput || !companySelect) {
            return;
        }
        const number = digitsOnly(numberInput.value);
        if (!number) {
            return;
        }
        const entry = {
            number,
            ru: ruValue(),
            disco: companySelect.value,
            searchBy: searchByInput ? searchByInput.value : "refno",
            ts: Date.now()
        };
        const entries = loadRecent().filter(
            (item) => !(item.number === entry.number && item.disco === entry.disco)
        );
        entries.unshift(entry);
        storeRecent(entries);
        renderRecent();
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
            chip.title = "Fill this search";

            const clock = document.createElementNS("http://www.w3.org/2000/svg", "svg");
            clock.setAttribute("viewBox", "0 0 24 24");
            clock.setAttribute("width", "14");
            clock.setAttribute("height", "14");
            clock.setAttribute("aria-hidden", "true");
            clock.innerHTML = '<path fill="currentColor" d="M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20zm1 10.6 4 2.4-1 1.6-5-3V7h2v5.6z"/>';
            chip.appendChild(clock);

            chip.appendChild(document.createTextNode(`${entry.number} (${entry.ru || "U"})`));

            const remove = document.createElement("span");
            remove.className = "recent-chip__remove";
            remove.setAttribute("role", "button");
            remove.setAttribute("aria-label", "Remove this search");
            remove.setAttribute("tabindex", "0");
            remove.textContent = "×";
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

            chip.addEventListener("click", () => {
                if (entry.disco && companySelect) {
                    const match = Array.from(companySelect.options).find(
                        (opt) => opt.value.toLowerCase() === String(entry.disco).toLowerCase()
                    );
                    if (match) {
                        companySelect.value = match.value;
                        syncCompany();
                    }
                }
                setMode(entry.searchBy === "appno" ? "CustomerId" : "ReferenceNo", { truncate: false });
                if (numberInput) {
                    numberInput.value = digitsOnly(entry.number).slice(0, modeMax(currentMode()));
                    updateCounter();
                }
                setRu(entry.ru || "U");
                form.scrollIntoView({ behavior: "smooth", block: "start" });
                if (numberInput) {
                    numberInput.focus({ preventScroll: true });
                }
            });
            recentChips.appendChild(chip);
        });
    }

    /* -- Bill-check loader overlay (Sample 1) --------------------------- */

    function showLoader() {
        if (loader) {
            loader.hidden = false;
        }
    }

    function hideLoader() {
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
        const code = option && option.value ? option.value : "";
        if (!code) {
            event.preventDefault();
            ensureAlert(form.dataset.msgNocompany || "Select a distribution company first.");
            /* The native select is visually hidden — focus the visible
               custom button instead so the user sees where to act. */
            if (customButton) {
                customButton.focus();
            } else if (companySelect) {
                companySelect.focus();
            }
            return;
        }

        if (option.dataset.pitc !== "true") {
            return; // K-Electric: the server renders its own page.
        }

        const digits = digitCount(numberInput ? numberInput.value : "");
        const mode = searchByInput ? searchByInput.value : "refno";
        const needed = mode === "appno" ? 8 : 14;
        if (digits < needed) {
            event.preventDefault();
            ensureAlert(
                mode === "appno"
                    ? form.dataset.msgShortid || "Enter a customer ID (at least 8 digits)."
                    : form.dataset.msgShortref || "Enter the 14-digit reference number."
            );
            if (numberInput) {
                numberInput.focus();
            }
            return;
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
        if (company && companySelect) {
            const match = Array.from(companySelect.options).find(
                (opt) => opt.value.toLowerCase() === company
            );
            if (match) {
                companySelect.value = match.value;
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
    setMode(currentMode(), { truncate: false });
    if (saveCheckbox) {
        saveCheckbox.checked = loadRecent().length > 0;
    }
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
