(() => {
    const panel = document.getElementById("reviewList");
    const tabs = document.querySelectorAll(".review-tabs button");
    const search = document.getElementById("reviewSearch");
    const ad = document.getElementById("adDetails");
    const dialog = document.getElementById("reviewDialog");
    const form = document.getElementById("decisionForm");
    const labels = { Pending: "No submissions awaiting approval", Approved: "No live posts", Denied: "No denied submissions", Unlinked: "No unlinked ads" };
    const headings = { Pending: "Recent requests", Approved: "Live listings", Denied: "Denied submissions", Unlinked: "Unlinked roommate ads" };
    let status = panel?.dataset.initial || "Pending";

    function render() {
        const counts = { Pending: 0, Approved: 0, Denied: 0, Unlinked: 0 };
        const term = search.value.trim().toLowerCase();
        for (const item of panel.querySelectorAll(".review-row")) {
            const matches = item.dataset.search.toLowerCase().includes(term);
            item.hidden = !matches || item.dataset.state !== status;
            if (matches) counts[item.dataset.state]++;
        }
        for (const tab of tabs) {
            tab.setAttribute("aria-pressed", String(tab.dataset.status === status));
            tab.querySelector("span").textContent = counts[tab.dataset.status];
        }
        const empty = document.getElementById("reviewEmpty");
        const feed = panel.querySelector(".review-feed");
        feed.dataset.status = status;
        feed.classList.toggle("searching", Boolean(term));
        feed.querySelector(".review-cards").dataset.count = counts[status];
        document.getElementById("queueTitle").textContent = headings[status];
        empty.hidden = counts[status] > 0;
        empty.querySelector("h2").textContent = term ? "No matching submissions" : labels[status];
        document.getElementById("clearReview").hidden = !term;
    }
    function selectStatus(next) {
        status = next;
        render();
        const url = new URL(location.href);
        url.hash = "";
        url.searchParams.set("status", next);
        history.replaceState(null, "", url);
    }
    function showRequest(hash) {
        const card = document.getElementById(hash.slice(1));
        if (!card?.matches(".review-row") || !panel.contains(card)) {
            Room.notify("This submission is no longer available.");
            return;
        }
        search.value = "";
        status = card.dataset.state;
        const url = new URL(location.href);
        if (url.searchParams.has("status")) {
            url.searchParams.set("status", status);
            history.replaceState(null, "", url);
        }
        render();
        card.scrollIntoView({ block: "nearest" });
    }
    if (panel && search && panel.querySelector(".review-feed")) {
        document.querySelector(".review-tabs").onsubmit = event => {
            event.preventDefault();
            if (event.submitter) selectStatus(event.submitter.dataset.status);
        };
        search.oninput = render;
        panel.addEventListener("click", event => {
            if (event.target.closest("#clearReview")) {
                search.value = "";
                render();
                search.focus();
            }
            if (event.target.closest("#showLive")) {
                event.preventDefault();
                selectStatus("Approved");
            }
        });
        panel.addEventListener("panel:updated", render);
        render();
        if (location.hash.startsWith("#review-")) showRequest(location.hash);
        window.addEventListener("hashchange", () => {
            if (location.hash.startsWith("#review-")) showRequest(location.hash);
        });
    }
    document.addEventListener("click", event => {
        const link = event.target.closest("a.notice-row");
        if (panel && link?.hash && link.hash === location.hash) showRequest(link.hash);
        const details = event.target.closest(".ad-details");
        if (details) {
            const card = details.closest(".review-row");
            const content = document.getElementById("adContent");
            content.replaceChildren(...[".review-student", ".owner-rent", ".review-actions"]
                .map(selector => card.querySelector(selector)?.cloneNode(true)).filter(Boolean));
            ad.showModal();
            return;
        }
        const button = event.target.closest("[data-decision]");
        if (!button) return;
        const row = button.closest(".review-actions");
        if (ad?.open) ad.close();
        form.reset();
        for (const key of ["Kind", "Id", "Version"]) form.elements[key].value = row.dataset[key.toLowerCase()];
        form.elements.Status.value = button.dataset.decision;
        const approve = button.dataset.decision === "Approved";
        document.getElementById("reviewTitle").textContent = button.textContent + " this " +
            (row.dataset.kind === "Hostel" ? "listing?" : "roommate ad?");
        document.getElementById("reviewSubject").textContent = row.dataset.title +
            (approve ? " will be visible to students." : " will be hidden from students.");
        document.getElementById("denialReason").hidden = approve;
        document.getElementById("confirmReview").textContent = button.textContent;
        document.getElementById("reviewError").textContent = "";
        dialog.showModal();
    });
    document.getElementById("cancelReview").onclick = () => dialog.close();
})();
