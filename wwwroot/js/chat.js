(() => {
    const panel = document.getElementById("refreshPanel");
    const composer = document.getElementById("composer");
    const input = document.getElementById("chatInput");
    const button = composer.querySelector("button");
    const status = document.getElementById("chatState");
    const error = document.getElementById("sendError");
    const selected = () => document.querySelector(".chat-header")?.dataset.active;
    const atEnd = log => log.scrollHeight - log.clientHeight - log.scrollTop < 36;
    let saved, pending = false, lastRead = 0, retry, stick = false, older = false;

    function controls() {
        button.disabled = !Room.online || pending || !input.value.trim();
    }
    let offlineWarning = setTimeout(() => status.hidden = false, 6000);
    Room.connectionChanged = online => {
        if (online) {
            clearTimeout(offlineWarning);
            status.hidden = true;
        } else if (status.hidden) {
            clearTimeout(offlineWarning);
            offlineWarning = setTimeout(() => status.hidden = false, 1500);
        }
        controls();
        if (!online) lastRead = 0;
    };
    Room.capture = () => {
        const log = document.getElementById("history");
        saved = log && { top: log.scrollTop, height: log.scrollHeight, end: atEnd(log),
            side: document.querySelector(".inbox-side").scrollTop };
    };
    Room.readReceipt = (id, through) => {
        if (Number(selected()) === id) {
            if (Number(document.querySelector(".bubble:last-child")?.dataset.message) <= through)
                document.querySelector(".inbox-link[aria-current] .red-count")?.remove();
        } else if (document.querySelector('.inbox-link[data-thread="' + id + '"] .red-count')) {
            Room.refresh();
        }
    };
    async function markRead() {
        const log = document.getElementById("history");
        if (!Room.online || document.hidden || !log?.clientHeight || !atEnd(log)) return;
        const through = Number(log.lastElementChild?.dataset.message);
        if (!through || through <= lastRead || !document.querySelector(".inbox-link[aria-current] .red-count")) return;
        lastRead = through;
        try {
            await Room.invoke("ReadMessages", Number(selected()), through);
            Room.readReceipt(Number(selected()), through);
        } catch { lastRead = 0; }
    }
    Room.history = () => {
        const header = document.querySelector(".chat-header");
        if (!header) return;
        panel.elements.namedItem("id").value = selected();
        composer.hidden = header.dataset.closed === "yes";
        const log = document.getElementById("history");
        if (saved) document.querySelector(".inbox-side").scrollTop = saved.side;
        if (older && saved) log.scrollTop = saved.top + log.scrollHeight - saved.height;
        else log.scrollTop = !saved || saved.end || stick ? log.scrollHeight : saved.top;
        older = stick = false;
        log.onscroll = markRead;
        const more = document.getElementById("older");
        if (more) more.onclick = () => {
            older = true;
            panel.elements.take.value = Number(panel.elements.take.value) + 50;
            panel.requestSubmit();
        };
        markRead();
    };

    function resize() {
        input.style.height = "auto";
        input.style.height = Math.min(input.scrollHeight, 128) + "px";
        controls();
    }
    input.oninput = () => { error.hidden = true; resize(); };
    input.onkeydown = event => {
        if (event.key === "Enter" && !event.shiftKey && !event.isComposing) {
            event.preventDefault();
            if (!button.disabled) composer.requestSubmit();
        }
    };
    composer.onsubmit = async event => {
        event.preventDefault();
        const body = input.value.trim();
        if (!body || pending || composer.hidden || !Room.online) return;
        const id = Number(selected());
        if (!retry || retry.body !== body || retry.id !== id) retry = { id, body, clientId: crypto.randomUUID() };
        error.hidden = true;
        pending = true;
        controls();
        try {
            await Room.invoke("SendMessage", id, body, retry.clientId);
            if (input.value.trim() === body) input.value = "";
            retry = null;
            stick = true;
            Room.refresh();
        } catch {
            error.textContent = "Message not confirmed. Check your connection and try again.";
            error.hidden = false;
        } finally {
            pending = false;
            resize();
            input.focus();
        }
    };
    document.addEventListener("visibilitychange", markRead);
    window.addEventListener("resize", markRead);
    window.addEventListener("focus", markRead);
    Room.history();
    controls();
})();
