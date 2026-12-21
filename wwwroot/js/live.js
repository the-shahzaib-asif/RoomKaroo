(() => {
    const status = document.getElementById("liveStatus");
    if (!status || !window.signalR) return;
    const connection = new signalR.HubConnectionBuilder()
        .withUrl(status.dataset.hub)
        .withAutomaticReconnect()
        .build();
    function state(online) {
        status.textContent = online ? "Live" : "Connecting…";
        status.classList.toggle("online", online);
    }
    const refresh = event => document.dispatchEvent(new CustomEvent("room:update", { detail: event }));
    for (const event of ["ListingsChanged", "RoommatesChanged", "InquiriesChanged"]) {
        connection.on(event, () => refresh(event));
    }
    connection.onreconnecting(() => state(false));
    connection.onreconnected(() => { state(true); refresh("all"); });
    let reconnectTimer;
    function retry() {
        state(false);
        clearTimeout(reconnectTimer);
        reconnectTimer = setTimeout(start, 5000);
    }
    async function start() {
        try {
            await connection.start();
            state(true);
            if (reconnectTimer) refresh("all");
        } catch { retry(); }
    }
    connection.onclose(retry);
    window.addEventListener("pageshow", event => { if (event.persisted) location.reload(); });
    start();
})();
