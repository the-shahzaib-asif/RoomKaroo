(() => {
    const url = document.currentScript.dataset.hub;
    if (!url || !window.signalR) return;
    const connection = new signalR.HubConnectionBuilder()
        .withUrl(url)
        .withAutomaticReconnect()
        .build();
    const bell = document.getElementById("bell");
    const sheet = document.getElementById("notifications");
    const markAll = document.getElementById("markAll");
    const messages = document.getElementById("messagesLink");
    const refresh = event => document.dispatchEvent(new CustomEvent("room:update", { detail: event }));
    Room.invoke = (method, ...args) => connection.invoke(method, ...args);
    let revision = 0, lastId, previousCount = 0;

    function badge(id, count, title) {
        const node = document.getElementById(id);
        if (!node) return;
        node.hidden = !count;
        node.textContent = count > 99 ? "99+" : String(count);
        node.parentElement.setAttribute("aria-label", count ? title + ", " + count + " unread" : title);
    }

    let renderedNotices;
    function render(notices) {
        // Opening the bell triggers a sync. Keep unchanged links in place under the cursor.
        const key = notices.map(item => item.id + ":" + item.isRead).join(",");
        if (key === renderedNotices) return;
        renderedNotices = key;
        const list = document.getElementById("noticeList");
        list.replaceChildren();
        if (!notices.length) list.textContent = "No notifications yet.";
        for (const item of notices) {
            const link = list.dataset;
            const href = item.inquiryId && messages ? messages.href + "/" + item.inquiryId :
                link.review && item.reviewId ? link.review + "#review-" + item.reviewKind + "-" + item.reviewId :
                item.reviewKind === "Hostel" ? link.hostel + (item.reviewId ? "#property-" + item.reviewId : "") :
                item.reviewKind === "Roommate" ? link.roommate + (item.reviewId ? "#ad-" + item.reviewId : "") : null;
            const row = document.createElement(href ? "a" : "div");
            if (href) {
                row.href = href;
                row.onclick = async event => {
                    if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
                    sheet.hidden = true;
                    bell.setAttribute("aria-expanded", "false");
                    if (item.isRead || !Room.online) return;
                    event.preventDefault();
                    try { await Room.invoke("ReadNotification", item.id); }
                    catch { Room.notify("Could not mark this notification as read.", true); }
                    window.location.assign(href);
                };
            }
            row.className = item.isRead ? "notice-row" : "notice-row unread";
            const title = document.createElement("strong");
            title.textContent = item.title;
            const time = document.createElement("time");
            time.dateTime = item.createdAt;
            time.textContent = new Date(item.createdAt).toLocaleString("en-GB", {
                day: "numeric", month: "short", hour: "numeric", minute: "2-digit", hour12: true
            });
            row.append(title, time);
            list.append(row);
        }
    }

    async function sync() {
        if (!bell || !Room.online) return;
        const version = ++revision;
        try {
            const data = await Room.invoke("GetActivity");
            if (version !== revision) return;
            const latest = data.notices[0];
            const welcome = bell.parentElement.dataset.welcome === "yes";
            if (latest && (welcome || (lastId !== undefined && latest.id > lastId))) {
                Room.notify(latest.title);
                bell.parentElement.dataset.welcome = "no";
            } else if (lastId !== undefined && data.unreadMessages > previousCount && !document.getElementById("history")) {
                Room.notify("New message received.");
            }
            lastId = latest?.id || 0;
            previousCount = data.unreadMessages;
            badge("messageCount", previousCount, "Messages");
            badge("notificationCount", data.unreadNotices, "Notifications");
            markAll.hidden = !data.unreadNotices;
            render(data.notices);
        } catch {
            if (Room.online && version === revision) Room.notify("Could not load notifications. Reopen the bell to retry.", true);
        }
    }

    if (bell) {
        function toggle(open) {
            sheet.hidden = !open;
            bell.setAttribute("aria-expanded", String(open));
            if (open) sync();
        }
        bell.onclick = () => toggle(sheet.hidden);
        document.addEventListener("click", event => {
            if (!bell.parentElement.contains(event.target)) toggle(false);
        });
        document.addEventListener("keydown", event => {
            if (event.key === "Escape" && !sheet.hidden) { toggle(false); bell.focus(); }
        });
        markAll.onclick = async () => {
            markAll.disabled = true;
            try { await Room.invoke("ReadNotifications", lastId); }
            catch { Room.notify("Could not mark notifications as read.", true); }
            finally { markAll.disabled = false; }
        };
    }

    for (const event of ["ListingsChanged", "RoommatesChanged", "InquiriesChanged", "ReviewChanged"]) {
        connection.on(event, () => {
            refresh(event);
            if (event === "InquiriesChanged" || event === "ReviewChanged") sync();
        });
    }
    connection.on("ActivityChanged", sync);
    connection.on("MessagesRead", (id, through) => {
        sync();
        Room.readReceipt?.(id, through);
    });

    function state(online) {
        Room.online = online;
        Room.connectionChanged?.(online);
        if (online) {
            sync();
            // Close the gap between rendering an inbox and establishing the connection.
            if (document.getElementById("inbox")) refresh("InquiriesChanged");
            if (document.getElementById("reviewList")) refresh("ReviewChanged");
        }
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
    if ("BroadcastChannel" in window) {
        const auth = new BroadcastChannel("roomkaroo-session");
        if (document.body.dataset.signedOut) auth.postMessage("signedOut");
        if (bell) auth.onmessage = () => location.reload();
    }
    start();
})();
