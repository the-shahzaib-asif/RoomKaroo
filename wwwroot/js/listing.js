(() => {
    const form = document.getElementById("addHostelForm");
    const photos = document.getElementById("hPhotos");
    const preview = document.getElementById("photoPreview");
    const alert = document.getElementById("photoError");
    const amenities = document.getElementById("hFacilities");
    const result = document.getElementById("publishedListing");
    const selected = [];

    function renderPhotos() {
        for (const old of preview.querySelectorAll("img")) URL.revokeObjectURL(old.src);
        preview.replaceChildren();
        const files = new DataTransfer();
        selected.forEach((file, index) => {
            files.items.add(file);
            const tile = document.createElement("div");
            const image = document.createElement("img");
            image.src = URL.createObjectURL(file);
            image.alt = index === 0 ? "Cover photo" : "Photo " + (index + 1);
            const remove = document.createElement("button");
            remove.type = "button";
            remove.textContent = "×";
            remove.setAttribute("aria-label", "Remove photo " + (index + 1));
            remove.onclick = () => {
                selected.splice(index, 1);
                alert.textContent = "";
                renderPhotos();
            };
            tile.append(image, remove);
            preview.append(tile);
        });
        photos.files = files.files;
        const change = document.getElementById("photoChange");
        if (change) change.textContent = selected.length
            ? "Saving will replace all current photos with the selection below."
            : "Keep these photos or replace the whole gallery.";
    }

    photos.onchange = () => {
        const incoming = [...photos.files];
        alert.textContent = "";
        if (selected.length + incoming.length > 6) {
            alert.textContent = "Select up to six photos in total.";
        } else if (incoming.some(file => !["image/jpeg", "image/png", "image/webp"].includes(file.type)
            || !file.size || file.size > 4 * 1024 * 1024)) {
            alert.textContent = "Choose JPG, PNG or WebP photos up to 4 MB each.";
        } else selected.push(...incoming);
        renderPhotos();
    };

    form.addEventListener("input", () => amenities.setCustomValidity(""));
    form.addEventListener("submit", event => {
        if (!amenities.value.trim() && !form.querySelector("input[name=Amenities]:checked")) {
            event.preventDefault();
            event.stopPropagation();
            amenities.setCustomValidity("Choose an amenity or add your own.");
            amenities.reportValidity();
        }
    });
    form.addEventListener("listing:published", event => {
        document.getElementById("viewPublished").href = event.detail.url;
        document.getElementById("publishedName").textContent = form.elements.Name.value.trim() + " is now visible to students.";
        form.reset();
        selected.length = 0;
        renderPhotos();
        alert.textContent = "";
        form.hidden = true;
        result.hidden = false;
        result.focus();
    });
    document.getElementById("anotherHostel")?.addEventListener("click", () => {
        result.hidden = true;
        form.hidden = false;
        form.elements.Name.focus();
    });
})();
