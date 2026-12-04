/* iWAPDA Bills — site-wide helpers (v3).
   The bill checker form is driven by bill-checker.js; this file only
   owns the DISCO hub region filter on the homepage. */
(() => {
    // Region filter for the DISCO hub on the homepage.
    const filterChips = Array.from(document.querySelectorAll("[data-filter]"));
    const discoCards = Array.from(document.querySelectorAll("#disco-grid .disco-card"));
    if (filterChips.length > 0 && discoCards.length > 0) {
        filterChips.forEach((chip) => {
            chip.addEventListener("click", () => {
                filterChips.forEach((c) => c.classList.remove("is-on"));
                chip.classList.add("is-on");
                const wanted = chip.getAttribute("data-filter") || "all";
                discoCards.forEach((card) => {
                    // Regions are "|" joined (multi-word keys like
                    // "Khyber Pakhtunkhwa" must survive the split).
                    const regions = (card.getAttribute("data-regions") || "").split("|");
                    const show = wanted === "all" || regions.indexOf(wanted) > -1;
                    card.classList.toggle("is-hidden", !show);
                });
            });
        });
    }
})();
