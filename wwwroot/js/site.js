// Microsoft jQuery Unobtrusive Ajax submits the forms and replaces data-ajax-update targets.
(() => {
    // Keep cards legible if an external photo fails, including newly refreshed panels.
    document.addEventListener("error", event => {
        if (event.target.matches?.(".listing-media img")) event.target.remove();
    }, true);
    for (const image of document.querySelectorAll(".listing-media img")) {
        if (image.complete && !image.naturalWidth) image.remove();
    }

    const filters = document.getElementById("filters");
    const panel = document.getElementById("refreshPanel");
    const feedback = document.getElementById("feedback");
    let noticeTimer, refreshTimer, filterTimer;

    function notify(message, isError = false) {
        clearTimeout(noticeTimer);
        feedback.textContent = message;
        feedback.classList.toggle("error", isError);
        feedback.hidden = false;
        noticeTimer = setTimeout(() => feedback.hidden = true, 4200);
    }

    // Capture the submit before Unobtrusive Ajax, including keyboard submissions on live panels.
    const dialog = document.getElementById("confirmAction");
    const accept = document.getElementById("acceptAction");
    let awaiting;
    document.addEventListener("submit", event => {
        const form = event.target;
        if (!form.dataset.confirm || form.confirmed) return;
        event.preventDefault();
        event.stopImmediatePropagation();
        awaiting = form;
        document.getElementById("confirmTitle").textContent = form.dataset.confirm;
        document.getElementById("confirmBody").textContent = form.dataset.description;
        accept.textContent = form.dataset.accept;
        dialog.showModal();
    }, true);
    document.getElementById("cancelAction").onclick = () => dialog.close();
    accept.onclick = () => {
        dialog.close();
        if (!awaiting?.isConnected) return notify("This page changed. Check the item and try again.", true);
        awaiting.confirmed = true;
        awaiting.requestSubmit();
        awaiting.confirmed = false;
    };

    function filter() {
        clearTimeout(filterTimer);
        const valid = filters.checkValidity();
        document.getElementById("filterAlert").textContent = valid ? "" : "Enter a positive whole number for rent.";
        if (valid) filters.requestSubmit();
    }

    function refresh() {
        clearTimeout(refreshTimer);
        refreshTimer = setTimeout(() => {
            if (filters) filter();
            else panel?.requestSubmit();
        }, 90);
    }

    // Callbacks are resolved by name from the Razor forms' data-ajax attributes.
    window.Room = {
        notify, refresh,
        begin(xhr) {
            if (this.method === "get") {
                this.pending?.abort();
                Room.capture?.();
            } else {
                if (this.pending) return false;
                this.querySelector("button").disabled = true;
            }
            this.pending = xhr;
            this.setAttribute("aria-busy", "true");
        },
        done(xhr) {
            if (this.pending !== xhr) return;
            this.pending = null;
            this.removeAttribute("aria-busy");
            if (this.method === "post") this.querySelector("button").disabled = false;
        },
        failed(xhr) {
            if (xhr.statusText === "abort") return;
            notify(xhr.responseJSON?.message || "Could not complete the request. Refresh and try again.", true);
        },
        filtered() {
            const count = document.querySelectorAll("#hostelGrid .riq-card").length;
            document.getElementById("resultCount").textContent = count + (count === 1 ? " hostel found" : " hostels found");
        },
        saved(result) {
            const button = this.querySelector(".btn-save");
            button.textContent = result.saved ? "Saved" : "Save";
            button.setAttribute("aria-pressed", String(result.saved));
            if (filters && (filters.pending || filters.elements.savedOnly.checked)) refresh();
        },
        inquired(result) {
            this.reset();
            const status = document.getElementById("inqFeedback");
            status.textContent = "Inquiry sent to the owner.";
            status.classList.add("fw-semibold");
            document.getElementById("openChat").href = result.url;
        },
        published() {
            this.reset();
            if (this.id !== "addHostelForm") notify("Roommate ad published.");
            else if (!Room.online) notify("Hostel listed successfully.");
            refresh();
        },
        removed() {
            notify(this.closest("#ownerPanel") ? "Listing removed. Your conversations are still available." : "Ad deleted.");
            refresh();
        }
    };

    filters?.addEventListener("input", event => {
        filters.pending?.abort();
        clearTimeout(filterTimer);
        if (event.target.matches("input[type=search], input[type=number]")) filterTimer = setTimeout(filter, 200);
        else filter();
    });
    filters?.addEventListener("reset", () => setTimeout(filter, 0));
    document.getElementById("inqMsg")?.addEventListener("input", () => {
        document.getElementById("inqFeedback").textContent = "";
    });
    document.addEventListener("room:update", event => {
        const active = document.querySelector("[data-refresh]");
        if (active && (event.detail === "all" || active.dataset.refresh.split(" ").includes(event.detail))) refresh();
    });
})();
