(() => {
    const $grid = $("#hostelGrid");
    const $feedback = $("#feedback");
    let noticeTimer;
    function notify(message, error = false) {
        clearTimeout(noticeTimer);
        $feedback.text(message).toggleClass("error", error).prop("hidden", false);
        noticeTimer = setTimeout(() => $feedback.prop("hidden", true), 4200);
    }
    function failure(xhr) {
        if (xhr.statusText === "abort") return;
        notify(xhr.responseJSON?.message || (xhr.status === 400
            ? "Check your details or refresh the page and try again."
            : "Could not complete the request. Please try again."), true);
    }
    function post(url, data, button, success, json = false) {
        const $button = $(button);
        if ($button.prop("disabled")) return;
        $button.prop("disabled", true);
        $.ajax({
            url, type: "POST", dataType: "json",
            headers: { RequestVerificationToken: $('meta[name="csrf-token"]').attr("content") },
            data: json ? JSON.stringify(data) : data,
            contentType: json ? "application/json" : "application/x-www-form-urlencoded; charset=UTF-8"
        }).done(success).fail(failure).always(() => $button.prop("disabled", false));
    }

    let filterRequest, filterTimer;
    function filter() {
        if (!$grid.length) return;
        filterRequest?.abort();
        const price = document.getElementById("filterPrice");
        if (!price.checkValidity()) {
            $("#resultCount").text("Enter a valid rent");
            return;
        }
        filterRequest = $.get($grid.data("filter"), {
            search: $("#searchBox").val(), area: $("#filterArea").val(),
            gender: $("#genderPills .active").data("gender"), maxPrice: price.value,
            savedOnly: $("#savedOnly").is(":checked")
        }).done(html => {
            $grid.html(html);
            const count = $grid.find(".riq-card").length;
            $("#resultCount").text(count + (count === 1 ? " hostel found" : " hostels found"));
        }).fail(failure);
    }
    $("#genderPills button").on("click", function () {
        $("#genderPills button").removeClass("active").attr("aria-pressed", "false");
        $(this).addClass("active").attr("aria-pressed", "true");
        filter();
    });
    $("#filterArea, #savedOnly").on("change", filter);
    $("#searchBox, #filterPrice").on("input", () => {
        filterRequest?.abort();
        clearTimeout(filterTimer);
        filterTimer = setTimeout(filter, 220);
    });
    $(document).on("click", ".btn-save", function () {
        post(document.body.dataset.save, { hostelId: this.dataset.id }, this, res => {
            $(this).text(res.saved ? "Saved" : "Save").attr("aria-pressed", res.saved);
            if ($("#savedOnly").is(":checked") || filterRequest?.readyState === 1) filter();
        });
    });

    // Refresh only the changing panel so form drafts, search filters and focus survive.
    let panelRequest, refreshTimer;
    function refresh(event) {
        if (event === "ListingsChanged" || event === "all") filter();
        const panel = document.querySelector("[data-refresh]");
        if (!panel || (event !== "all" && !panel.dataset.refresh.split(" ").includes(event))) return;
        clearTimeout(refreshTimer);
        refreshTimer = setTimeout(() => {
            panelRequest?.abort();
            panelRequest = $.get(location.pathname + location.search).done(html => {
                const next = new DOMParser().parseFromString(html, "text/html").getElementById(panel.id);
                if (!next) return notify("Please refresh to sign in again.", true);
                const scroll = panel.querySelector(".inbox-side")?.scrollTop;
                panel.replaceChildren(...next.childNodes);
                if (scroll) panel.querySelector(".inbox-side")?.scrollTo(0, scroll);
            }).fail(failure);
        }, 100);
    }
    document.addEventListener("room:update", event => refresh(event.detail));
    $("#inquiryForm, #roommateForm, #addHostelForm").on("submit", function (event) {
        event.preventDefault();
        const listing = this.id === "addHostelForm";
        const inquiry = this.id === "inquiryForm";
        const data = listing ? {
            name: $("#hName").val(), area: $("#hArea").val(), gender: $("#hGender").val(),
            price: Number($("#hPrice").val()), availableBeds: Number($("#hBeds").val()),
            facilities: $("#hFacilities").val(), address: $("#hAddress").val(),
            description: $("#hDescription").val()
        } : $(this).serialize();
        post(this.action, data, this.querySelector("button"), () => {
            this.reset();
            if (inquiry) $("#inqFeedback").addClass("text-success").text("Inquiry sent to the owner.");
            else {
                refresh(listing ? "ListingsChanged" : "RoommatesChanged");
                notify(listing ? "Hostel published." : "Ad published.");
            }
        }, listing);
    });
    $(document).on("click", "[data-remove]", function () {
        const hostel = this.closest("#ownerPanel");
        if (!confirm(hostel ? "Delete this listing, its inquiries and saves?" : "Delete your roommate ad?")) return;
        post(this.dataset.remove, { id: this.dataset.id }, this, () => {
            refresh(hostel ? "ListingsChanged" : "RoommatesChanged");
            notify(hostel ? "Listing deleted." : "Ad deleted.");
        });
    });
})();
