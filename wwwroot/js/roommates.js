(() => {
    const dialog = document.getElementById("roommateContact");
    const form = dialog.querySelector("form");
    document.getElementById("roommateList").addEventListener("click", event => {
        const button = event.target.closest(".contact-student");
        if (!button || form.hasAttribute("aria-busy")) return;
        if (form.elements.id.value !== button.dataset.id) form.reset();
        form.elements.id.value = button.dataset.id;
        form.querySelector('[role="alert"]').textContent = "";
        document.getElementById("contactName").textContent = "Message " + button.dataset.name;
        document.getElementById("contactContext").textContent = button.dataset.context;
        dialog.showModal();
    });
    document.getElementById("cancelContact").onclick = () => dialog.close();
})();
