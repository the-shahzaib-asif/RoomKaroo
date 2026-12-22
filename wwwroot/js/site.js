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

    // Confirm submissions from both static and refreshed panels before calling fetch.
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

    const headers = { "X-Requested-With": "XMLHttpRequest" };
    let currentRequest;

    // Only the results panel is replaced. A slow response cannot undo a newer search.
    async function loadPanel() {
        clearTimeout(filterTimer);
        currentRequest?.abort();
        if (!filters && !panel) return;
        const controller = currentRequest = new AbortController();
        const url = new URL((filters || panel).dataset.url, location.href);
        const target = document.getElementById(filters ? "hostelGrid" : panel.dataset.target);
        if (filters) {
            const price = document.getElementById("filterPrice");
            const valid = price.checkValidity();
            document.getElementById("filterAlert").textContent = valid ? "" : "Enter a positive whole number for rent.";
            if (!valid) {
                target.removeAttribute("aria-busy");
                return;
            }
            url.searchParams.set("search", document.getElementById("searchBox").value.trim());
            url.searchParams.set("area", document.getElementById("filterArea").value);
            url.searchParams.set("gender", filters.querySelector("input[name=gender]:checked").value);
            if (price.value) url.searchParams.set("maxPrice", price.value);
            if (document.getElementById("savedOnly")?.checked) url.searchParams.set("savedOnly", "true");
        } else if (panel.dataset.target === "threadContent") {
            if (panel.dataset.thread) url.searchParams.set("id", panel.dataset.thread);
            url.searchParams.set("take", panel.dataset.take);
        }

        target.setAttribute("aria-busy", "true");
        try {
            const response = await fetch(url, { headers, signal: controller.signal });
            if (controller.signal.aborted) return;
            if (target === details && response.status === 404) {
                details.replaceChildren();
                document.getElementById("reviewDialog")?.close();
                document.getElementById("unavailableListing").hidden = false;
                document.title = "Listing unavailable · RoomKaroo";
                return;
            }
            if (!response.ok || response.redirected) throw new Error();
            const html = await response.text();
            if (controller.signal.aborted) return;
            if (target === details) return updateDetails(html);
            Room.capture?.();
            target.innerHTML = html;
            target.dispatchEvent(new Event("panel:updated"));
            if (filters) {
                const count = target.querySelectorAll(".riq-card").length;
                document.getElementById("resultCount").textContent = count + (count === 1 ? " hostel found" : " hostels found");
            } else Room.history?.();
        } catch (error) {
            if (error.name !== "AbortError") notify("Could not refresh this section. Please try again.", true);
        } finally {
            if (currentRequest === controller) target.removeAttribute("aria-busy");
        }
    }

    function refresh() {
        clearTimeout(refreshTimer);
        refreshTimer = setTimeout(loadPanel, 90);
    }
    window.Room = { notify, refresh, loadPanel };

    // FormData carries the Razor antiforgery token and any selected photos.
    document.addEventListener("submit", async event => {
        const form = event.target;
        if (!form.dataset.operation) return;
        event.preventDefault();
        if (form.hasAttribute("aria-busy")) return;
        const button = form.querySelector("button[type=submit]") || form.querySelector("button");
        form.setAttribute("aria-busy", "true");
        button.disabled = true;
        try {
            const response = await fetch(form.action, { method: "POST", headers, body: new FormData(form) });
            const result = await response.json().catch(() => null);
            if (!response.ok || !result) {
                const message = result?.message || "Could not complete the request. Please try again.";
                if (form.closest("dialog") && response.status !== 409) {
                    form.querySelector('[role="alert"]').textContent = message;
                } else {
                    form.closest("dialog")?.close();
                    notify(message, true);
                    if (response.status === 409) refresh();
                }
                return;
            }
            switch (form.dataset.operation) {
                case "review":
                    form.closest("dialog").close();
                    const detail = document.getElementById("reviewListing");
                    if (detail) {
                        window.location.assign(detail.dataset.return);
                        return;
                    }
                    notify(result.message);
                    refresh();
                    break;
                case "contact":
                    window.location.assign(result.url);
                    break;
                case "saved":
                    button.setAttribute("aria-pressed", String(result.saved));
                    button.title = result.saved ? "Remove from saved" : "Save hostel";
                    if (filters && (document.getElementById("savedOnly")?.checked ||
                        document.getElementById("hostelGrid").hasAttribute("aria-busy"))) refresh();
                    break;
                case "inquired":
                    form.reset();
                    document.getElementById("inqFeedback").textContent = "Inquiry sent to the owner.";
                    const chat = document.getElementById("openChat");
                    chat.href = result.url;
                    chat.hidden = false;
                    break;
                case "published":
                    if (form.id === "addHostelForm") {
                        form.dispatchEvent(new CustomEvent("listing:published", { detail: result }));
                    } else {
                        form.reset();
                        notify("Roommate ad submitted for review.");
                        refresh();
                    }
                    break;
                case "removed":
                    notify(form.closest("#ownerPanel") ? "Listing removed. Your conversations are still available." : "Ad deleted.");
                    refresh();
                    break;
            }
        } catch {
            const error = "Could not confirm the change. Please check your connection.";
            if (form.closest("dialog")) form.querySelector('[role="alert"]').textContent = error;
            else notify(error, true);
        } finally {
            button.disabled = false;
            form.removeAttribute("aria-busy");
        }
    });

    filters?.addEventListener("input", event => {
        currentRequest?.abort();
        clearTimeout(filterTimer);
        if (event.target.matches("input[type=search], input[type=number]")) filterTimer = setTimeout(loadPanel, 200);
        else loadPanel();
    });
    filters?.querySelector(".reset-filters").addEventListener("click", () => {
        for (const input of filters.querySelectorAll("input,select")) {
            if (input.type === "radio" || input.type === "checkbox") input.checked = input.defaultChecked;
            else if (input.tagName === "SELECT") input.selectedIndex = 0;
            else input.value = "";
        }
        loadPanel();
    });

    function setupDetails() {
        document.getElementById("inqMsg")?.addEventListener("input", () => {
            document.getElementById("inqFeedback").textContent = "";
        });
        const viewer = document.getElementById("photoViewer");
        if (viewer) {
            const cover = document.querySelector(".detail-photo .listing-media img");
            if (!cover) return;
            const thumbs = [...document.querySelectorAll(".gallery-thumbs button")];
            const full = viewer.querySelector("img");
            let current = 0;
            function selectPhoto(index) {
                const count = thumbs.length || 1;
                current = (index + count) % count;
                if (thumbs.length) cover.src = thumbs[current].querySelector("img").src;
                thumbs.forEach((thumb, i) => thumb.setAttribute("aria-pressed", String(i === current)));
                if (viewer.open) {
                    full.src = cover.src;
                    viewer.querySelector("[role=status]").textContent = "Photo " + (current + 1) + " of " + count;
                }
            }
            thumbs.forEach((button, i) => button.onclick = () => selectPhoto(i));
            document.querySelector(".open-photo").onclick = () => {
                viewer.showModal();
                selectPhoto(current);
            };
            viewer.querySelector("button[autofocus]").onclick = () => viewer.close();
            for (const button of viewer.querySelectorAll("[data-step]"))
                button.onclick = () => selectPhoto(current + Number(button.dataset.step));
            viewer.onkeydown = event => {
                if (event.key === "ArrowLeft") selectPhoto(current - 1);
                if (event.key === "ArrowRight") selectPhoto(current + 1);
            };
        }
    }

    const details = document.getElementById("hostelDetails");
    if (details) setupDetails();

    function updateDetails(html) {
        const current = details.querySelector("[data-listing-version]");
        const next = document.createElement("template");
        next.innerHTML = html;
        const listing = next.content.querySelector("[data-listing-version]");
        if (!listing) throw new Error("Expected hostel details");
        // An unrelated listing changed. Refresh recommendations without touching the draft or gallery.
        if (current && current.dataset.listingVersion === listing.dataset.listingVersion) {
            current.querySelector("#relatedHostels").replaceWith(listing.querySelector("#relatedHostels"));
            return;
        }
        document.getElementById("unavailableListing").hidden = true;
        details.replaceChildren(next.content);
        document.title = details.querySelector("h1").textContent + " · RoomKaroo";
        setupDetails();
    }

    let areaRequest;
    async function refreshAreas() {
        const area = document.getElementById("filterArea");
        areaRequest?.abort();
        areaRequest = new AbortController();
        try {
            const response = await fetch(area.dataset.areas, { headers, signal: areaRequest.signal });
            if (!response.ok) return;
            const options = await response.text();
            const previous = area.value;
            area.replaceChildren(new Option("All areas", "All"));
            area.insertAdjacentHTML("beforeend", options);
            area.value = previous;
            if (!area.value) {
                area.value = "All";
                refresh();
            }
        } catch (error) {
            if (error.name !== "AbortError") notify("Could not refresh areas.", true);
        }
    }

    document.addEventListener("room:update", event => {
        if (filters && (event.detail === "ListingsChanged" || event.detail === "all")) refreshAreas();
        const active = document.querySelector("[data-refresh]");
        if (active && (event.detail === "all" || active.dataset.refresh.split(" ").includes(event.detail))) refresh();
    });
})();
