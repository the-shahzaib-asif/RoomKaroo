(() => {
    const panel = document.getElementById("reviewList");
    const tabs = document.querySelectorAll(".review-tabs button");
    const filter = document.getElementById("reviewFilter");
    const search = document.getElementById("reviewSearch");
    const clear = document.getElementById("clearReview");
    const ad = document.getElementById("adDetails");
    const empty = document.getElementById("reviewEmpty");
    const dialog = document.getElementById("reviewDialog");
    const form = document.getElementById("decisionForm");
    const labels = { Pending: "No submissions awaiting approval", Approved: "No live posts", Denied: "No denied submissions" };
    let status = "Pending";
    try {
        const saved = sessionStorage.getItem("roomkaroo.reviewTab");
        if (Object.hasOwn(labels, saved)) status = saved;
    } catch {}
    function render() {
        const counts = { Pending: 0, Approved: 0, Denied: 0 };
        const term = search.value.trim().toLowerCase();
        for (const item of panel.children) {
            const matches = (!filter.value || item.dataset.kind === filter.value) &&
                item.dataset.search.toLowerCase().includes(term);
            item.hidden = !matches || item.dataset.state !== status;
            if (matches) counts[item.dataset.state]++;
        }
        for (const tab of tabs) {
            tab.setAttribute("aria-pressed", String(tab.dataset.status === status));
            tab.querySelector("span").textContent = counts[tab.dataset.status];
        }
        empty.hidden = counts[status] > 0;
        empty.querySelector("h2").textContent = term ? "No matching submissions" : labels[status];
        clear.hidden = !term && !filter.value;
    }
    function selectStatus(next) {
        status = next;
        try { sessionStorage.setItem("roomkaroo.reviewTab", status); } catch {}
        render();
    }
    function resetFilters() {
        search.value = filter.value = "";
        render();
    }
    function showRequest(hash) {
        const card = document.getElementById(hash.slice(1));
        if (!card || card.parentElement !== panel) {
            Room.notify("This submission is no longer available.");
            return;
        }
        search.value = filter.value = "";
        selectStatus(card.dataset.state);
        card.scrollIntoView({ block: "nearest" });
    }
    if (panel) {
        for (const tab of tabs) tab.onclick = () => {
            if (location.hash) history.replaceState(null, "", location.pathname);
            selectStatus(tab.dataset.status);
        };
        filter.onchange = render;
        search.oninput = render;
        clear.onclick = resetFilters;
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
                .map(selector => card.querySelector(selector).cloneNode(true)));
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
