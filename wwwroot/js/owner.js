(() => {
    const panel = document.getElementById("ownerPanel");
    const tools = document.getElementById("ownerTools");
    const search = document.getElementById("ownerSearch");
    const modes = tools.querySelectorAll("[data-mode]");

    function filter() {
        const rows = panel.querySelectorAll(".listing-row");
        tools.hidden = !rows.length;
        if (!rows.length) search.value = "";
        const value = search.value.trim().toLowerCase();
        let matches = 0;
        for (const row of rows) {
            row.hidden = !row.dataset.search.toLowerCase().includes(value);
            if (!row.hidden) matches++;
        }
        document.getElementById("ownerNoResults").hidden = !rows.length || matches > 0;
        document.getElementById("ownerResultCount").textContent = matches === 1 ? "1 listing" : matches + " listings";
    }
    search.addEventListener("input", filter);
    document.getElementById("clearOwnerSearch").onclick = () => {
        search.value = "";
        filter();
        search.focus();
    };
    panel.addEventListener("panel:updated", filter);
    function showListing(hash) {
        const card = document.getElementById(hash.slice(1));
        if (!card || card.parentElement !== panel) {
            Room.notify("This listing is no longer available.");
            return;
        }
        search.value = "";
        filter();
        card.scrollIntoView({ block: "nearest" });
    }
    window.addEventListener("hashchange", () => {
        if (location.hash.startsWith("#property-")) showListing(location.hash);
    });
    document.addEventListener("click", event => {
        const link = event.target.closest("a.notice-row");
        if (link?.hash && link.hash === location.hash) showListing(link.hash);
    });

    function setView(mode) {
        panel.classList.toggle("list-view", mode === "list");
        for (const button of modes) button.setAttribute("aria-pressed", String(button.dataset.mode === mode));
    }
    for (const button of modes) button.onclick = () => {
        setView(button.dataset.mode);
        try { localStorage.setItem("roomkaroo.listingView", button.dataset.mode); } catch {}
    };
    try { if (localStorage.getItem("roomkaroo.listingView") === "list") setView("list"); } catch {}

    function closeMenu(event) {
        const open = panel.querySelector(".listing-menu[open]");
        if (open && !open.contains(event.target)) open.open = false;
    }
    document.addEventListener("click", closeMenu);
    document.addEventListener("focusin", closeMenu);
    panel.addEventListener("keydown", event => {
        const menu = event.target.closest(".listing-menu[open]");
        if (event.key === "Escape" && menu) {
            menu.open = false;
            menu.querySelector("summary").focus();
        }
    });
    filter();
    if (location.hash.startsWith("#property-")) showListing(location.hash);
})();
