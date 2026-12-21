(() => {
    const panel = document.getElementById("reviewList");
    const tabs = document.querySelectorAll(".review-tabs button");
    const filter = document.getElementById("reviewFilter");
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
        for (const item of panel.children) {
            const matches = !filter.value || item.dataset.kind === filter.value;
            item.hidden = !matches || item.dataset.state !== status;
            if (matches) counts[item.dataset.state]++;
        }
        for (const tab of tabs) {
            tab.setAttribute("aria-pressed", String(tab.dataset.status === status));
            tab.querySelector("span").textContent = counts[tab.dataset.status];
        }
        empty.hidden = counts[status] > 0;
        empty.querySelector("h2").textContent = labels[status];
    }
    for (const tab of tabs) tab.onclick = () => {
        status = tab.dataset.status;
        try { sessionStorage.setItem("roomkaroo.reviewTab", status); } catch {}
        render();
    };
    if (panel) {
        filter.onchange = render;
        panel.addEventListener("panel:updated", render);
        render();
    }
    document.addEventListener("click", event => {
        const button = event.target.closest("[data-decision]");
        if (!button) return;
        const row = button.closest(".review-actions");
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
