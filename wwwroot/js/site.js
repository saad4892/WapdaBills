(function () {
    const form = document.getElementById("bill-form");
    if (!form) {
        return;
    }

    const regionInput = document.getElementById("Region");
    const companySelect = document.getElementById("Company");
    const searchByInput = document.getElementById("SearchBy");
    const number = document.getElementById("Number");
    const ruRow = document.getElementById("ru-row");
    const keNote = document.getElementById("ke-note");
    const pitcFields = document.getElementById("pitc-fields");
    const pitcMeta = document.getElementById("pitc-meta");
    const submitBtn = document.getElementById("open-bill");

    const modal = document.getElementById("ref-help-modal");
    const openHelp = document.getElementById("ref-help-open");
    const closeHelp = document.getElementById("ref-help-close");
    const dismissHelp = document.getElementById("ref-help-dismiss");
    let lastHelpFocus = null;

    function selectedOption() {
        if (!companySelect) return null;
        return companySelect.options[companySelect.selectedIndex] || null;
    }

    function digitCount(value) {
        return String(value || "").replace(/\D/g, "").length;
    }

    function syncSearchBy() {
        if (!searchByInput || !number) return;
        const digits = digitCount(number.value);
        const mode = digits > 0 && digits < 14 ? "appno" : "refno";
        searchByInput.value = mode;
        if (ruRow) {
            ruRow.hidden = mode === "appno";
        }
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
        // Button labels come from the form's data attributes (Site Content in
        // admin); the literals below are the fallback when they are absent.
        if (submitBtn) {
            const checkLabel = form.dataset.labelCheck || "Check Bill";
            const keLabel = form.dataset.labelKe || "Open K-Electric";
            if (!code) {
                submitBtn.textContent = checkLabel;
            } else if (!isPitc) {
                submitBtn.textContent = keLabel;
            } else {
                submitBtn.textContent = checkLabel;
            }
        }
        syncSearchBy();
    }

    function ensureAlert(message) {
        let alertBox = form.querySelector(".alert");
        if (!alertBox) {
            alertBox = document.createElement("div");
            alertBox.className = "alert";
            alertBox.setAttribute("role", "alert");
            const grid = form.querySelector(".bill-tool__grid");
            if (grid) {
                form.insertBefore(alertBox, grid);
            } else {
                form.prepend(alertBox);
            }
        }
        alertBox.textContent = message;
        alertBox.hidden = false;
        return alertBox;
    }

    if (companySelect) {
        companySelect.addEventListener("change", syncCompany);
    }
    if (number) {
        number.addEventListener("input", syncSearchBy);
        number.addEventListener("change", syncSearchBy);
    }

    form.addEventListener("submit", function (event) {
        const option = selectedOption();
        const code = option && option.value ? option.value : "";
        if (!code) {
            event.preventDefault();
            ensureAlert(form.dataset.msgNocompany || "Select a distribution company first.");
            companySelect.focus();
            return;
        }

        if (option.dataset.pitc !== "true") {
            return;
        }

        const digits = digitCount(number.value);
        syncSearchBy();
        const mode = searchByInput.value;
        const needed = mode === "appno" ? 8 : 14;
        if (digits < needed) {
            event.preventDefault();
            ensureAlert(mode === "appno"
                ? (form.dataset.msgShortid || "Enter a customer ID (at least 8 digits).")
                : (form.dataset.msgShortref || "Enter the 14-digit reference number."));
            number.focus();
            return;
        }

        submitBtn.disabled = true;
        submitBtn.classList.add("is-loading");
        submitBtn.textContent = form.dataset.msgChecking || "Checking bill...";
    });

    function openModal() {
        if (!modal) return;
        lastHelpFocus = document.activeElement;
        if (typeof modal.showModal === "function") {
            modal.showModal();
        } else {
            modal.setAttribute("open", "");
        }
        const focusTarget = closeHelp || dismissHelp;
        if (focusTarget) focusTarget.focus();
    }

    function closeModal() {
        if (!modal) return;
        if (typeof modal.close === "function") {
            modal.close();
        } else {
            modal.removeAttribute("open");
        }
        if (lastHelpFocus && typeof lastHelpFocus.focus === "function") {
            lastHelpFocus.focus();
        }
    }

    if (openHelp) openHelp.addEventListener("click", openModal);
    if (closeHelp) closeHelp.addEventListener("click", closeModal);
    if (dismissHelp) dismissHelp.addEventListener("click", closeModal);
    if (modal) {
        modal.addEventListener("click", function (event) {
            if (event.target === modal) closeModal();
        });
        modal.addEventListener("cancel", function (event) {
            event.preventDefault();
            closeModal();
        });
    }

    // Honor /?company=&region= deep-links from SEO landings / nav CTAs.
    (function applyDeepLink() {
        const params = new URLSearchParams(window.location.search);
        const company = (params.get("company") || "").toLowerCase();
        if (company && companySelect) {
            const match = Array.from(companySelect.options).find(function (opt) {
                return opt.value.toLowerCase() === company;
            });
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
    })();

    syncCompany();

    // Region filter for the DISCO hub on the homepage.
    const filterChips = Array.from(document.querySelectorAll("[data-filter]"));
    const discoCards = Array.from(document.querySelectorAll("#disco-grid .disco-card"));
    if (filterChips.length > 0 && discoCards.length > 0) {
        filterChips.forEach(function (chip) {
            chip.addEventListener("click", function () {
                filterChips.forEach(function (c) { c.classList.remove("is-on"); });
                chip.classList.add("is-on");
                const wanted = chip.getAttribute("data-filter") || "all";
                discoCards.forEach(function (card) {
                    const regions = (card.getAttribute("data-regions") || "").split(" ");
                    const show = wanted === "all" || regions.indexOf(wanted) > -1;
                    card.classList.toggle("is-hidden", !show);
                });
            });
        });
    }
})();
