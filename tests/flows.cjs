const { chromium } = require("playwright-core");
const assert = require("node:assert/strict");
const { randomUUID } = require("node:crypto");
const run = randomUUID().slice(0, 8);
const baseURL = process.argv[2];
assert.match(baseURL, /^(?:http:\/\/127\.0\.0\.1|https:\/\/localhost):\d+$/, "Use npm test from the tests folder");
const tag = "Canal View Student Residence";
const names = { Finder: ["Sara Malik", "Ayesha Khan"], Lister: ["Zain Ahmed", "Amir Ali"] };
const preferences = "Looking for a quiet roommate near campus. Shared kitchen and Wi-Fi preferred.";
async function capture(page, name) {
  if (!process.env.ROOMIQ_SCREENSHOTS) return;
  const path = require("node:path").join(process.env.ROOMIQ_SCREENSHOTS, name + ".jpg");
  await page.locator("#feedback").waitFor({ state: "hidden" });
  await page.evaluate(() => window.scrollTo(0, 0));
  await page.screenshot({ path, fullPage: true, quality: 90 });
}
const errors = [];
const secure = baseURL.startsWith("https:");
const sockets = [];
let count = 0;
async function main() {
  const channel = process.env.ROOMIQ_BROWSER || "chrome";
  assert.ok(["chrome", "msedge"].includes(channel), "Choose chrome or msedge");
  const browser = await chromium.launch({ channel });
  console.log("Browser", channel, browser.version());
  try {
    async function page() {
      const p = await browser.newPage({ baseURL });
      p.setDefaultTimeout(20000);
      p.on("console", m => {
        if (m.type() === "error" && /SignalR|WebSocket|negotiat|connection/i.test(m.text()))
          console.log("Connection diagnostic", m.text().split("?")[0].slice(0,220));
      });
      p.on("requestfailed", req => {
        if (req.url().startsWith(baseURL) && req.failure()?.errorText !== "net::ERR_ABORTED")
          console.log("Failed request", new URL(req.url()).pathname, req.failure()?.errorText);
      });
      p.on("websocket", ws => sockets.push(ws.url()));
      await p.route(url => url.origin !== baseURL && /^https?:$/.test(url.protocol), route => route.abort());
      p.on("pageerror", (e) => errors.push(e.message));
      p.on("response", (r) => {
        if (r.status() >= 500) errors.push(r.status() + " " + r.url());
      });
      return p;
    }
    function check(value, label) {
      assert.ok(value, label);
      count++;
      console.log("PASS", label);
    }
    async function open(p, url) {
      await p.goto(url, { waitUntil: "domcontentloaded" });
      if (await p.locator("script[data-hub]").count()) await p.waitForFunction(() => window.Room?.online);
    }
    async function signup(role, n) {
      const p = await page();
      await open(p, "/Identity/Account/Register");
      await p.fill('[name="Input.FullName"]', names[role][n-1]);
      await p.fill('[name="Input.Email"]', role + n + run + "@example.test");
      await p.selectOption('[name="Input.UserRole"]', role);
      const pw = "Qa!" + randomUUID();
      await p.fill('[name="Input.Password"]', pw);
      await p.fill('[name="Input.ConfirmPassword"]', pw);
      await p.click("#registerSubmit");
      await p.waitForFunction(() => window.Room?.online);
      check(
        p.url().endsWith(role === "Finder" ? "FinderHome" : "ListerDashboard"),
        role + " " + n + " registration and landing",
      );
      await p.locator("#feedback").filter({ hasText: "Account created successfully" }).waitFor();
      check(await p.isHidden("#notificationCount"), role + " signup success is a receipt, not unread");
      p.login = { email: role + n + run + "@example.test", pw };
      check((await p.innerText("#feedback")).includes("Account created successfully"), role + " signup notification");
      return p;
    }
    async function post(p, action, form = {}, withToken = true) {
      const el = p.locator("input[name=__RequestVerificationToken]").first();
      if (withToken) form.__RequestVerificationToken = await el.inputValue();
      const res = await p.request.post("/Home/" + action + "Ajax", {
        form,
        headers: { "X-Requested-With": "XMLHttpRequest" },
      });
      return res.status();
    }
    const { layout, report } = require("./layout.cjs");
    const guest = await page();
    await open(guest, "/Identity/Account/Lockout");
    await layout(guest, "lockout");
    await open(guest, "/Account/Signup?userRole=Lister");
    check(guest.url().includes("/Identity/Account/Register") &&
      await guest.inputValue('[name="Input.UserRole"]') === "Lister", "legacy signup link selects the owner form");
    const missing = await guest.goto("/Home/Details/99999999");
    check(missing.status() === 404, "missing hostel returns a 404");
    await layout(guest, "not-found");
    await open(guest, "/Home/Messages");
    check(guest.url().includes("/Identity/Account/Login"), "guest redirected to scaffolded login");
    await layout(guest, "login");
    await guest.fill('[name="Input.Email"]', "unknown-" + run + "@example.test");
    await guest.fill('[name="Input.Password"]', "Incorrect1!");
    await guest.click("#login-submit");
    await guest.getByText("Invalid email or password.").waitFor();
    check(await guest.isVisible("#account"), "invalid credentials keep the guest on the form");
    await layout(guest,"invalid-login");
    await open(guest, "/Identity/Account/Register");
    await layout(guest, "register");
    await open(guest, "/Admin");
    check(guest.url().includes("/Identity/Account/Login"), "guest cannot open the dashboard by URL");
    check((await guest.request.post("/Admin/DecideAjax")).status() === 401, "guest cannot post decisions");
    await open(guest, "/Identity/Account/Register?userRole=Admin");
    check(await guest.inputValue('[name="Input.UserRole"]') === "Finder" &&
      !(await guest.locator('option[value="Admin"]').count()), "registration cannot preselect administrator");
    const invalidRole = await guest.request.post("/Identity/Account/Register", { form: {
      "Input.FullName":"Invalid role", "Input.Email":run+"@example.test", "Input.UserRole":"Admin",
      "Input.Password":"Example123", "Input.ConfirmPassword":"Example123",
      __RequestVerificationToken: await guest.locator("#registerForm input[name=__RequestVerificationToken]").inputValue()
    }});
    check((await invalidRole.text()).includes("Choose a valid account type.") &&
      (await guest.request.get("/Admin", {headers:{"X-Requested-With":"XMLHttpRequest"}})).status()===401,
      "Identity rejects an administrator signup on the server");
    await open(guest, "/Home/FinderHome");
    const admin = await page();
    await open(admin, "/Identity/Account/Login");
    await admin.fill('[name="Input.Email"]', "admin@roomkaroo.local");
    await admin.fill('[name="Input.Password"]', process.env.Admin__Password);
    await admin.click("#login-submit");
    await admin.waitForSelector("#reviewEmpty");
    await admin.waitForFunction(() => window.Room?.online);
    check(await admin.isVisible('#reviewEmpty') && !(await admin.locator("#messagesLink").count()),
      "single admin sign-in opens an empty review queue without personal conversations");
    async function decide(kind, status, note = "") {
      const row = admin.locator('.review-row:visible[data-kind="' + kind + '"]').first();
      await row.locator('[data-decision="' + status + '"]').click();
      if (note) await admin.fill("#reviewNote", note);
      const response = admin.waitForResponse(r => r.url().includes("DecideAjax"));
      await admin.click("#confirmReview");
      const decision = await response;
      check(decision.ok(), kind + " decision " + status);
      await admin.waitForSelector("#reviewDialog", { state: "hidden" });
    }
    async function clearNotices(p) {
      await p.click("#bell");
      await p.click("#markAll");
      await badge(p, "notification", 0);
      await p.keyboard.press("Escape");
    }
    const [s, t] = await Promise.all([signup("Finder", 1), signup("Finder", 2)]);
    const [o, u] = await Promise.all([signup("Lister", 1), signup("Lister", 2)]);
    await Promise.all([layout(o, "empty-owner"), layout(admin, "empty-admin")]);
    await open(guest, "/Identity/Account/Register");
    await guest.fill('[name="Input.FullName"]',"Student");
    await guest.fill('[name="Input.Email"]',s.login.email.toUpperCase());
    await guest.selectOption('[name="Input.UserRole"]',"Lister");
    await guest.fill('[name="Input.Password"]',"ValidTest1!");
    await guest.fill('[name="Input.ConfirmPassword"]',"ValidTest1!");
    await guest.click("#registerSubmit");
    await guest.locator('[data-valmsg-for="Input.Email"]').filter({hasText:"already registered"}).waitFor();
    const duplicate = await guest.innerText("#registerForm");
    check((duplicate.match(/already registered/g)||[]).length===1 && !duplicate.includes("already taken"),
      "duplicate student email on owner signup produces a single inline error");
    await layout(guest, "duplicate-email");
    await open(guest, "/Home/FinderHome");
    await open(s, "/Home/ListerDashboard");
    await layout(s, "access-denied");
    check(s.url().includes("/Identity/Account/AccessDenied"), "student denied owner route");
    await open(s, "/Home/FinderHome");
    await open(o, "/Home/Roommates");
    check(o.url().includes("/Identity/Account/AccessDenied"), "owner denied student route");
    await open(o, "/Home/ListerDashboard");
    for (const p of [s, o]) {
      const direct = await p.request.get("/Admin?role=Admin");
      check(direct.url().includes("/Identity/Account/AccessDenied") && !(await direct.text()).includes('id="reviewList"'),
        "direct admin URL is denied regardless of query role");
      check((await p.request.get("/Admin", { headers: { "X-Requested-With": "XMLHttpRequest" } })).status() === 403,
        "review queue restricted to admin");
      check((await p.request.post("/Admin/DecideAjax", { form: { Kind:"Hostel",Id:1,Version:1,Status:"Approved",
        __RequestVerificationToken:await p.locator("input[name=__RequestVerificationToken]").first().inputValue() } })).status() === 403,
        "non-admin cannot change a decision");
    }
    check((await u.locator(".listing-row").count()) === 0, "new owner sees no listings");
    check((await post(guest, "AddRoommate", {}, false)) === 401, "guest write blocked");
    check((await post(o, "ToggleSave", { hostelId: 1 })) === 403, "owner cannot save");
    check(
      (await post(o, "SendInquiry", { hostelId: 1, message: "Hi" })) === 403,
      "owner cannot inquire",
    );
    check((await post(o, "AddRoommate")) === 403, "owner cannot post ads");
    check((await post(s, "AddHostel")) === 403, "student cannot list");
    check(
      (await post(s, "ToggleSave", { hostelId: 1 }, false)) === 400,
      "missing antiforgery token rejected",
    );
    check(
      (await post(o, "AddHostel", {
        Name: "Invalid",
        Gender: "Boys",
        Area: "Anarkali",
        Price: -1,
        Facilities: "test",
      })) === 400,
      "invalid rent rejected",
    );
    await open(s, "/Home/ListHostel");
    check(s.url().includes("/Identity/Account/AccessDenied"), "students cannot open listing form");
    await open(s, "/Home/FinderHome");
    check(!(await o.locator("#addHostelForm").count()), "My listings is separate from publishing");
    await o.locator(".main-links a[href$=ListHostel]").click();
    await o.waitForFunction(() => window.Room?.online);
    await open(u, "/Home/ListHostel");
    await layout(o, "list-hostel");
    const validListing = { Name: tag, Area: "Wapda Town", Gender: "Girls", Facilities: "Wi-Fi", Price: 18765, AvailableBeds: 1 };
    check(await post(o, "AddHostel", { ...validListing, AvailableBeds: 0 }) === 400, "server rejects zero beds");
    const token = await o.locator("#addHostelForm [name=__RequestVerificationToken]").inputValue();
    const invalid = await o.request.post("/Home/AddHostelAjax", {
      multipart: { ...validListing, __RequestVerificationToken: token, Photos: {
        name: "invalid.jpg", mimeType: "image/jpeg", buffer: Buffer.from("invalid image")
      }}
    });
    check(invalid.status() === 400, "invalid photo rejected before publication");
    await o.fill("#hName", tag);
    await o.fill("#hFacilities", "WiFi, Study area");
    await o.fill("#hPrice", "18765");
    await o.fill("#hArea", "Wapda Town");
    await o.check('[name=Amenities][value="Laundry"]');
    await o.fill("#hDescription", "Quiet rooms near the university.");
    await o.selectOption("#hGender", "Girls");
    await o.fill("#hBeds", "1");
    await o.fill("#hAddress", "Green street");
    await o.fill("#hBeds", "0");
    check(!(await o.locator("#hBeds").evaluate(el => el.checkValidity())), "zero beds blocked in the editor");
    await o.fill("#hBeds", "1");
    const first = { name: "first.png", mimeType: "image/png", buffer: await o.locator(".riq-logo").screenshot() };
    const second = { name: "second.jpg", mimeType: "image/jpeg", buffer: await o.locator(".listing-page .page-heading").screenshot({type:"jpeg"}) };
    await o.setInputFiles("#hPhotos", [first, second]);
    await o.setInputFiles("#hPhotos", [first, second, first, second, first]);
    check(await o.isVisible("#photoError") && await o.locator("#photoPreview img").count() === 2,
      "over-limit upload preserves the existing two gallery files");
    await o.click('#photoPreview [aria-label="Remove photo 2"]');
    await o.setInputFiles("#hPhotos", second);
    check((await o.locator("#photoPreview img").count()) === 2, "photo previews, removal and re-selection");
    await u.fill("#hName", "Untouched draft");
    const ajax = o.waitForResponse((r) => r.url().includes("AddHostelAjax"));
    await o.click('#addHostelForm button[type="submit"]');
    const add = await ajax;
    if (!add.ok()) throw Error("Listing failed " + add.status() + " " + (await add.text()).slice(0,450));
    check(add.ok() && add.request().resourceType() === "fetch", "listing via native fetch AJAX");
    const id = (await add.json()).id;
    await o.locator("#feedback").filter({ hasText: "Hostel submitted for review" }).waitFor();
    await o.waitForSelector("#publishedListing");
    check(await o.isHidden("#notificationCount"), "listing success without sender badge");
    await layout(o, "submitted");
    await o.click("#viewPublished");
    await o.waitForSelector(".gallery-thumbs");
    check((await o.locator(".gallery-thumbs button").count()) === 2 &&
        !(await o.getByText("View on Google Maps").count()), "multiple uploaded photos and no inferred map link");
    const cover = o.locator(".detail-photo .listing-media img");
    const before = await cover.getAttribute("src");
    await o.locator(".gallery-thumbs button").last().click();
    await o.waitForFunction(() => document.querySelector(".detail-photo img")?.naturalWidth > 0);
    check(before !== await cover.getAttribute("src") && (await o.innerText("main")).includes("Laundry") &&
        (await o.innerText("main")).includes("Quiet rooms"), "photo switch, descriptions and amenities");
    await o.click(".open-photo");
    await o.locator("#photoViewer [role=status]").filter({hasText:"Photo 2 of 2"}).waitFor();
    await o.keyboard.press("ArrowLeft");
    await o.waitForFunction(() => document.querySelector("#photoViewer img")?.naturalWidth > 0);
    check(await o.getAttribute("#photoViewer img", "src") === new URL(before, baseURL).href,
      "photo viewer opens the current photo and supports keyboard navigation");
    await layout(o, "photo-viewer");
    await o.click('#photoViewer [data-step="1"]');
    await o.keyboard.press("Escape");
    check(await o.isHidden("#photoViewer") && await cover.getAttribute("src") !== before,
      "closing the viewer preserves the selected cover");
    await open(o, "/Home/ListerDashboard");
    const requestCard = admin.locator("#review-Hostel-"+id);
    await requestCard.waitFor();
    await badge(admin,"notification",1);
    check(await admin.isVisible("#bell") && (await admin.textContent("#noticeList")).includes("Hostel awaiting review · " + tag) &&
      (await requestCard.innerText()).includes(names.Lister[0]), "admin receives the live hostel request, correct owner and bell count");
    await admin.fill("#reviewSearch","unmatched");
    await admin.waitForSelector("#reviewEmpty");
    await admin.fill("#reviewSearch",names.Lister[0]);
    check(await requestCard.isVisible(), "admin can find the submission by owner name");
    await admin.click('[data-status="Approved"]');
    await admin.click("#bell");
    await admin.click('#noticeList a[href$="#review-Hostel-'+id+'"]');
    await requestCard.waitFor();
    await badge(admin,"notification",0);
    check(await admin.isHidden("#notifications") && !(await admin.inputValue("#reviewSearch")),
      "admin notice opens the right card and clears unrelated filters");
    check(await o.isVisible(".owner-actions a:has-text('View details')") &&
      (await o.getAttribute(".owner-actions .btn-dark-riq","href")) === (await requestCard.locator(".review-details").getAttribute("href")),
      "owner and admin cards link directly to the same listing");
    await layout(o, "owner-grid");
    check(!(await guest.getByText(tag).count()) && await o.isVisible('[data-state="Pending"]') &&
      !(await o.locator(".owner-stats,.inquiry-preview,.owner-columns").count()), "owner sees pending card without chat and totals");
    await o.fill("#ownerSearch", "unrelated-test");
    await o.waitForSelector("#ownerNoResults");
    await o.click("#clearOwnerSearch");
    await o.click('[data-mode="list"]');
    check(await o.isVisible("#ownerPanel.list-view .listing-row"), "search, clear and compact owner view");
    await layout(o, "owner-list");
    await o.click('[data-mode="grid"]');
    await layout(admin);
    check((await guest.request.get("/Home/Details/"+id)).status()===404 &&
      (await s.request.get("/Home/Photo/"+id+"?position=1")).status()===404 &&
      await post(s,"ToggleSave",{hostelId:id})===404 &&
      await post(s,"SendInquiry",{hostelId:id,message:"Hi"})===404,
      "pending details, photos, saves and inquiries private");
    check((await u.request.get("/Home/EditHostel/"+id)).status()===404 &&
      await post(u,"EditHostel",{...validListing,id})===404,"only the author can edit a listing");
    await admin.click(".review-details");
    check(await admin.isVisible(".gallery-thumbs") && (await admin.innerText("main")).includes("Quiet rooms"),"admin can inspect full gallery and details");
    await layout(admin, "review-details");
    await admin.click('#reviewListing [data-decision="Denied"]');
    await admin.fill("#reviewNote", "Please check the rent.");
    await layout(admin, "deny-dialog");
    await admin.click("#confirmReview");
    await admin.waitForSelector("#reviewEmpty");
    await admin.waitForFunction(() => window.Room?.online);
    check(admin.url().endsWith("/Admin"),"deny from the detail screen returns to the queue");
    await o.locator("#ownerPanel .review-note").filter({ hasText: "Please check the rent" }).waitFor();
    await badge(admin,"notification",0);
    check(await admin.isHidden("#notificationCount"),"decision clears the resolved request from the admin unread count");
    await badge(o,"notification",1);
    check(!(await s.getByText(tag).count()) && (await o.innerText("#noticeList")).includes("Hostel listing denied"),
      "denial hidden from search and delivered privately");
    await o.fill("#ownerSearch","no-match");
    await o.click("#bell");
    await o.click('#noticeList a[href$="#property-'+id+'"]');
    await o.waitForSelector("#property-"+id+":target");
    await badge(o,"notification",0);
    check(!(await o.inputValue("#ownerSearch")),"owner notice reveals the correct filtered-out card");
    await o.click(".edit-listing");
    await layout(o, "edit-hostel");
    check((await o.inputValue("#hName"))===tag && (await o.locator(".current-photos img").count())===2 &&
      await o.isChecked('[name=Amenities][value="Laundry"]'), "edit preloads gallery, name and amenities");
    await o.fill("#hDescription","Edited room description");
    await o.click('#addHostelForm button[type="submit"]');
    await o.waitForSelector("#publishedListing");
    await open(o,"/Home/ListerDashboard");
    await admin.waitForSelector('.review-row[data-state="Pending"][data-version="3"]');
    await badge(admin,"notification",1);
    check((await admin.textContent("#noticeList")).includes("Updated hostel awaiting review"),"resubmission delivers a new admin alert");
    const reviewToken = await admin.locator("#decisionForm [name=__RequestVerificationToken]").inputValue();
    const stale = await admin.request.post("/Admin/DecideAjax",{form:{Kind:"Hostel",Id:id,Version:1,Status:"Approved",__RequestVerificationToken:reviewToken}});
    check(stale.status()===409,"outdated decision cannot approve edited content");
    await decide("Hostel","Approved");
    await badge(o,"notification",1);
    await o.waitForSelector('.post-state[data-state="Approved"]');
    await badge(admin,"notification",0);
    await admin.click('[data-status="Approved"]');
    await requestCard.waitFor();
    check((await o.textContent("#noticeList")).includes("Hostel listing approved · " + tag) &&
      await requestCard.locator(".review-details").isVisible() && await u.isHidden("#notificationCount"),
      "live listing has View details and approval reaches only its owner");
    await admin.click('[data-status="Pending"]');
    await clearNotices(o);
    check((await u.request.get("/Home/Photo/"+id+"?position=1")).status()===404,
      "another owner cannot open the listing gallery directly");
    check((await guest.request.get("/Home/Photo/"+id+"?position=1")).ok(),"approval publishes retained gallery");
    await Promise.all(
      [guest, s, o].map((p) => p.getByText(tag, { exact: true }).first().waitFor()),
    );
    check(
      (await u.inputValue("#hName")) === "Untouched draft" && !(await u.getByText(tag).count()),
      "SignalR listing refresh scoped and draft preserved",
    );
    await Promise.all([layout(o), layout(s, "explore"), layout(guest, "guest-explore")]);
    check((await post(u, "DeleteHostel", { id })) === 404, "owner cannot delete another listing");
    check((await post(s, "DeleteHostel", { id })) === 403, "student cannot delete listing");
    const results = s.waitForResponse(r => r.url().includes("FilterHostelsAjax") && r.url().includes("Canal"));
    const originalPage = await s.evaluate(() => performance.timeOrigin);
    await s.fill("#searchBox", "Canal");
    const response = await results;
    check(response.ok() && response.request().resourceType() === "fetch" &&
      !(await response.text()).includes("<html") && !await s.locator("form#filters").count() &&
      (await s.evaluate(() => performance.timeOrigin)) === originalPage, "form-free server search returns only the results panel");
    await s.getByText("1 hostel found").waitFor();
    await s.locator("label[for=gender-Boys]").click();
    await s.getByText("0 hostels found").waitFor();
    await s.locator("label[for=gender-Girls]").click();
    await s.getByText("1 hostel found").waitFor();
    await s.fill("#filterPrice", "-1");
    await s.locator("#filterAlert").filter({hasText:"positive whole number"}).waitFor();
    check(await s.locator(".riq-card").count() === 1, "invalid rent leaves the previous results intact");
    await s.fill("#filterPrice", "18000");
    await s.getByText("0 hostels found").waitFor();
    await s.fill("#filterPrice", "18765");
    await s.getByText("1 hostel found").waitFor();
    await s.selectOption("#filterArea", "Anarkali");
    await s.getByText("0 hostels found").waitFor();
    await s.selectOption("#filterArea", "Wapda Town");
    await s.getByText("1 hostel found").waitFor();
    check((await s.locator(".riq-card").count()) === 1, "combined search, gender, area and price");
    await s.locator(".btn-save").click();
    await s.waitForSelector('.btn-save[aria-pressed="true"] svg');
    await s.click(".reset-filters");
    await s.check("#savedOnly");
    await s.getByText("1 hostel found").waitFor();
    await s.locator(".riq-card h5").first().click();
    await s.waitForSelector(".btn-save");
    check(
      (await s.getAttribute(".btn-save", "aria-pressed")) === "true",
      "saved state persisted across navigation",
    );
    await layout(s, "details");
    check(await s.isHidden("#openChat"), "inquiry link stays hidden until the conversation exists");
    await s.click(".btn-save");
    await s.waitForSelector('.btn-save[aria-pressed="false"] svg');
    check(
      (await post(s, "SendInquiry", { hostelId: id, message: "  " })) === 400,
      "empty inquiry rejected",
    );
    const question = "Can I visit on Saturday morning?";
    await s.fill("#inqMsg", question);
    await s.click("#inquiryForm button");
    await badge(o, "message", 1);
    check(!(await o.innerText("#ownerPanel")).includes(question), "new inquiry updates badges without exposing message text in My listings");
    await s.getByText("Inquiry sent to the owner.").waitFor();
    async function badge(p, name, n) {
      await p.waitForFunction(([key, target]) => {
        const el = document.getElementById(key);
        return target === 0 ? el.hidden : !el.hidden && Number(el.textContent) === target;
      }, [name + "Count", n]);
    }
    await Promise.all([badge(o, "message", 1), badge(o, "notification", 1), badge(s, "notification", 0)]);
    await s.click("#bell");
    await s.locator("#noticeList").getByText("Inquiry sent successfully").waitFor();
    check(await s.isHidden("#markAll") && await s.isHidden("#notificationCount"), "inquiry sender sees a receipt without an unread alert");
    await s.keyboard.press("Escape");
    await o.click("#bell");
    await o.click("#markAll");
    await badge(o, "notification", 0);
    await o.keyboard.press("Escape");
    check(await o.isHidden("#notifications") && await o.isVisible("#messageCount"), "owner clears bell separately from unread messages");
    const threadPath = await s.getAttribute("#openChat", "href");
    const thread = Number(threadPath.split("/").at(-1));
    check(thread > 0, "inquiry links to its own conversation");
    await Promise.all([o, s, u, t].map((p) => open(p, "/Home/Messages")));
    check(
      (await o.innerText("main")).includes(question) &&
        (await s.innerText("main")).includes(question),
      "SignalR and persistent inbox",
    );
    check(
      !(await u.innerText("main")).includes(question) &&
        !(await t.innerText("main")).includes(question),
      "other accounts have no inquiry access",
    );
    await badge(o, "message", 0);
    async function verifyPartner(p, name, context) {
      const partner = await p.locator(".chat-header strong").textContent();
      const selected = await p.locator(".inbox-link[aria-current] strong").textContent();
      check(partner === name && selected === name && (await p.innerText(".chat-header")).includes(context),
        "chat header and selected thread show the correct partner " + name + " and context " + context);
    }
    await verifyPartner(s,names.Lister[0],"Owner · "+tag);
    await verifyPartner(o,names.Finder[0],"Student · "+tag);
    check((await admin.request.get(threadPath, {headers:{"X-Requested-With":"XMLHttpRequest"}})).status() === 403,
      "admin cannot read private hostel inquiries");
    check(!/Connecting|Live/.test(await o.innerText("footer")) && await s.isHidden("#chatState"),
      "normal SignalR connection stays in the background");
    check(await o.evaluate(() => {
      const color = (selector) => getComputedStyle(document.querySelector(selector)).backgroundColor;
      return color("footer") === "rgb(29, 29, 31)" && color("body") === "rgb(251, 251, 253)"
        && color("#notificationCount") === "rgb(206, 39, 66)";
    }), "original monochrome palette and red unread badges");
    check(await s.isHidden("#notificationCount"), "read state retained after navigation");
    await Promise.all([layout(s, "inbox"), layout(u, "empty-inbox")]);

    const send = async (p, body) => {
      await p.fill("#chatInput", body);
      await p.click("#composer button");
      await p.locator("#history .mine").getByText(body, { exact: true }).first().waitFor();
    };
    async function invoke(p, body, key = randomUUID()) {
      return p.evaluate(async ([threadId, text, nonce]) => {
        try {
          await Room.invoke("SendMessage", threadId, text, nonce);
          return true;
        } catch { return false; }
      }, [thread, body, key]);
    }
    const ownerReply = "Yes, Saturday at 11 AM works.";
    const studentReply = "Thanks! <b>I'll visit</b> " + run;
    await s.fill("#chatInput", "Do not erase my draft");
    await send(o, ownerReply);
    await s.locator("#history .theirs").getByText(ownerReply).waitFor();
    check((await s.inputValue("#chatInput")) === "Do not erase my draft", "owner to student live delivery preserves drafts");
    await capture(o, "owner-chat");
    await s.fill("#chatInput", studentReply);
    await s.press("#chatInput", "Enter");
    await o.locator("#history .theirs").getByText(studentReply).waitFor();
    check(!(await o.locator("#history b").count()), "student to owner via Enter with encoded markup");
    check(!(await invoke(t, "wrong student")) && !(await invoke(u, "wrong owner")), "unrelated users cannot send to the thread");
    check(!(await invoke(guest, "guest")), "anonymous connection denied private calls");
    for (const p of [t, u]) {
      const denied = await p.request.get(threadPath);
      check(denied.status() === 404 && !(await denied.text()).includes(ownerReply), "other account cannot open private history");
    }
    check(!(await invoke(s, "  ")) && !(await invoke(o, "a".repeat(2001))), "empty and overlong replies rejected");
    await open(s, "/Home/FinderHome");
    const nonce = randomUUID();
    const unique = "Retry " + run;
    check((await invoke(o, unique, nonce)) && (await invoke(o, unique, nonce)), "same message retry acknowledged");
    await badge(s, "message", 1);
    await send(o, "Second reply " + run);
    await badge(s, "message", 2);
    await send(o, "Third reply " + run);
    await badge(s, "message", 3);
    check(await t.isHidden("#messageCount") && await u.isHidden("#messageCount"), "only recipient sees counts 1, 2, 3");
    await s.setViewportSize({ width: 390, height: 844 });
    await s.click("#messagesLink");
    await s.waitForFunction(() => window.Room?.online);
    await badge(s, "message", 3);
    await s.click(".inbox-link");
    await s.waitForSelector("#composer");
    await badge(s, "message", 0);
    check((await s.locator("#history .bubble").count()) === 6, "mobile opens persisted thread without duplicate sends");
    await layout(s, "thread");
    await open(o, threadPath);
    check((await o.locator("#history .bubble").count()) === 6, "owner history survives reload");
    const [a,b] = await Promise.all([invoke(o, "From owner"), invoke(s, "From student")]);
    assert.ok(a && b, "simultaneous sends acknowledged");
    await Promise.all([o, s].map((p) => p.waitForFunction(() => document.querySelectorAll(".bubble").length === 8)));
    check(a && b, "simultaneous two-way messages reach both sessions");
    for (let pair = 1; pair <= 24; pair++) {
      const results = await Promise.all([invoke(o, "Owner " + pair), invoke(s, "Student " + pair)]);
      assert.deepEqual(results, [true, true], "delivery of pair " + pair);
    }
    await Promise.all([o, s].map((p) => p.waitForFunction(() => document.querySelectorAll(".bubble").length === 50)));
    await s.click("#older");
    await s.waitForFunction(() => document.querySelectorAll(".bubble").length === 56);
    await s.locator("#history").press("End");
    await badge(s,"message",0);
    const bodies = await s.locator(".bubble span").allTextContents();
    check(new Set(bodies).size === 56 && bodies[0] === question, "25 simultaneous send pairs and earlier history with zero lost or duplicate messages");
    await post(s, "SendInquiry", { hostelId: id, message: "Another inquiry" });
    await o.locator("#history").getByText("Another inquiry").waitFor();
    await badge(o, "notification", 1);
    check((await o.locator(".inbox-link").count()) === 1, "repeat inquiry reuses thread");
    const secondQuestion = "Can I visit too? " + run;
    await o.fill("#chatInput", "Draft for the first student");
    check(await post(t, "SendInquiry", { hostelId: id, message: secondQuestion }) === 200, "second student can start a separate chat");
    await o.locator(".inbox-link").filter({ hasText: secondQuestion }).waitFor();
    await badge(o, "notification", 2);
    check(await t.isHidden("#notificationCount"), "two incoming inquiries raise the owner bell to 2 with no sender count");
    await badge(o, "message", 1);
    check((await o.inputValue("#chatInput")) === "Draft for the first student" &&
      !(await o.innerText("#history")).includes(secondQuestion) && !(await s.innerText("main")).includes(secondQuestion),
      "new thread leaves existing selection, private messages and draft intact");
    await o.locator(".inbox-link").filter({ hasText: secondQuestion }).click();
    await o.waitForFunction(() => window.Room?.online);
    await o.locator("#history").getByText(secondQuestion).waitFor();
    await badge(o, "message", 0);
    await t.locator("#history").getByText(secondQuestion).waitFor();
    await send(o, "Visit at noon");
    await t.locator("#history .theirs").getByText("Visit at noon").waitFor();
    check(!(await s.innerText("main")).includes("Visit at noon"), "owner responds to second student without leaking messages");
    await Promise.all([s, t].map((p) => open(p, "/Home/Roommates")));
    await s.fill("#University", "PUCIT");
    await s.fill("#Area","Faisal Town");
    await s.fill("#Budget", "18000");
    await s.fill("#Preferences", preferences);
    await s.selectOption("#Gender","Girls");
    const adForm = {University:"PUCIT", Area:"Faisal Town", Gender:"Girls", Budget:18000, Preferences:preferences};
    check(await post(s,"AddRoommate",{...adForm, Budget:0}) === 400 &&
      await post(s,"AddRoommate",{...adForm, Area:"123"}) === 400 &&
      await post(s,"AddRoommate",{...adForm, Preferences:"  "}) === 400,
      "roommate form rejects zero budget, numeric areas and empty preferences");
    await s.click("#roommateForm button");
    await s.getByText(preferences).waitFor();
    const adId = await s.locator(".delete-button").first().getAttribute("data-id");
    check(!await t.getByText(preferences).count() && await post(t,"ContactRoommate",{id:adId,message:"hello"})===404,
      "roommate ad invisible and messaging unavailable pending review");
    await badge(admin,"notification",1);
    const roomCard = admin.locator("#review-Roommate-"+adId);
    await roomCard.waitFor();
    check((await admin.textContent("#noticeList")).includes("Roommate ad awaiting review · "+names.Finder[0]) &&
      await roomCard.locator("h2").textContent() === names.Finder[0], "admin receives roommate ad with student name");
    check(await admin.isVisible(".live-preview .preview-entry") && await admin.isVisible("#queueTitle"),
      "dashboard shows recent requests beside the live listing preview");
    await admin.click("#bell");
    await capture(admin, "admin-request");
    await layout(admin, "notifications");
    await admin.keyboard.press("Escape");
    await roomCard.locator(".ad-details").click();
    check((await admin.innerText("#adDetails")).includes(preferences) && (await admin.innerText("#adDetails")).includes("PUCIT"),
      "roommate details include preferences and university");
    await capture(admin, "roommate-review");
    await layout(admin, "ad-dialog");
    await admin.click('#adDetails [data-decision="Denied"]');
    await admin.fill("#reviewNote","Add your living preferences.");
    await admin.click("#confirmReview");
    await badge(admin,"notification",0);
    await badge(s,"notification",1);
    await s.getByText(/Add your living preferences/).waitFor();
    await admin.click('[data-status="Denied"]');
    await decide("Roommate","Approved");
    await badge(s,"notification",2);
    await t.getByText(preferences).waitFor();
    await s.click("#bell");
    await capture(s,"student-decisions");
    await s.keyboard.press("Escape");
    check((await s.textContent("#noticeList")).includes("Roommate ad denied") &&
      (await s.textContent("#noticeList")).includes("Roommate ad approved") &&
      await t.isHidden("#notificationCount"), "both roommate decisions reach the author only");
    await admin.click('[data-status="Pending"]');
    check(await post(s,"ContactRoommate",{id:adId,message:"hello"})===404 &&
      await post(o,"ContactRoommate",{id:adId,message:"hello"})===403,
      "no self chat or owner access to roommate ads");
    const priorUnread = Number(await s.textContent("#messageCount"));
    check(priorUnread === 0, "viewing the latest hostel message clears earlier unread counts");
    await t.click(".contact-student");
    await layout(t, "contact");
    check(await t.textContent("#contactName")==="Message "+names.Finder[0] &&
      (await t.textContent("#contactContext")).includes("PUCIT"),"roommate inquiry identifies the student and university");
    await t.fill("#introMessage","Is a quiet roommate okay?");
    await t.click('#roommateContact button[type="submit"]');
    await t.locator("#history .mine").getByText("Is a quiet roommate okay?").waitFor();
    const peerPath = new URL(t.url()).pathname;
    await badge(s,"message",priorUnread+1);
    await badge(s,"notification",3);
    check((await s.textContent("#noticeList")).includes("Roommate inquiry from "+names.Finder[1]) &&
      await t.isHidden("#notificationCount") && await t.isHidden("#messageCount"),
      "only the ad author receives the named roommate inquiry alert");
    await verifyPartner(t,names.Finder[0],"Roommate · PUCIT · Faisal Town");
    check((await o.request.get(peerPath)).status()===404 && !(await o.innerText("main")).includes("quiet roommate"),
      "private roommate chat excluded from owner inbox");
    await s.click("#bell");
    await s.click('#noticeList a[href$="'+peerPath+'"]');
    await s.waitForFunction(() => window.Room?.online);
    await s.waitForSelector(".chat-header");
    await badge(s,"notification",2);
    check(await s.locator(".notice-row.unread").count() === 2, "opening one notification preserves both unrelated unread decisions");
    await verifyPartner(s,names.Finder[1],"Roommate · PUCIT · Faisal Town");
    await badge(s,"message",priorUnread);
    await send(s,"Yes, that works.");
    await t.locator("#history .theirs").getByText("Yes, that works.").waitFor();
    await send(t,"Let's discuss the budget.");
    await s.locator("#history .theirs").getByText("Let's discuss the budget.").waitFor();
    await open(s,peerPath);
    check((await s.innerText("#history")).includes("Let's discuss the budget.") && await s.isVisible(".chat-header a[href$='#ad-" + adId + "']"),
      "private student chat works both ways and survives reload");
    await capture(s,"roommate-chat");
    await Promise.all([s,t].map(p=>open(p,"/Home/Roommates")));
    await layout(s, "roommates");
    const del = s.locator(".delete-button").first();
    const ad = await del.getAttribute("data-id");
    check(
      (await post(t, "DeleteRoommate", { id: ad })) === 404,
      "student cannot delete someone else's post",
    );
    await del.click();
    await layout(s, "delete-ad");
    await s.click("#cancelAction");
    check(await del.isVisible(), "cancel keeps roommate ad");
    await del.click();
    await s.click("#acceptAction");
    await t.getByText(preferences).waitFor({ state: "detached" });
    check(!(await t.getByText(preferences).count()), "live roommate add and delete");
    await open(t,peerPath);
    await t.waitForSelector(".chat-closed");
    await layout(t, "archived");
    check(await t.isHidden("#composer"),"deleting roommate ad closes its private thread");
    await open(o, "/Home/ListerDashboard");
    await o.click(".listing-menu summary");
    await o.locator(".listing-row .delete-button").first().click();
    await o.keyboard.press("Escape");
    check(await o.isHidden("#confirmAction"), "Escape cancels listing removal");
    if (!await o.isVisible(".listing-row .delete-button")) await o.click(".listing-menu summary");
    await o.locator(".listing-row .delete-button").first().click();
    await o.click("#acceptAction");
    await guest.getByText(tag, { exact: true }).waitFor({ state: "detached" });
    check(
      (await post(s, "ToggleSave", { hostelId: id })) === 404,
      "listing removal and stale saves",
    );
    check((await s.request.get("/Home/Photo/" + id + "?position=1")).status() === 404, "removed listing photo unavailable");
    await open(s, threadPath);
    await s.locator(".chat-closed").waitFor();
    await s.click("#older");
    await s.locator("#history").getByText(question).waitFor();
    check(await s.isHidden("#composer"), "removed listing preserves read-only conversation");
    check(!(await invoke(s, "closed")), "archived conversation rejects replies");
    await s.locator("#logoutForm button").click();
    await layout(s, "logout");
    await s.click("#acceptAction");
    check(new URL(s.url()).pathname === "/", "sign out");
    await s.waitForFunction(() => window.Room?.online);
    await open(s, "/Home/Roommates");
    check(s.url().includes("/Identity/Account/Login"), "private pages require reauthentication");
    await s.fill('[name="Input.Email"]', s.login.email);
    await s.fill('[name="Input.Password"]', s.login.pw);
    await s.click("#login-submit");
    await s.waitForFunction(() => window.Room?.online);
    await open(s, threadPath);
    await s.click("#older");
    await s.locator("#history").getByText(ownerReply).waitFor();
    check(await s.isHidden("#composer"),
      "read-only history survives sign out and login");
    await open(o, "/Home/ListHostel");
    await o.fill("#hName", "Campus Lodge");
    await o.fill("#hArea", "Faisal Town");
    await o.fill("#hPrice", "12000");
    await o.check("input[name=Amenities][value=Parking]");
    await o.click('#addHostelForm button[type="submit"]');
    await o.waitForSelector("#publishedListing");
    await o.locator("#feedback").filter({ hasText: "Hostel submitted for review" }).waitFor();
    await badge(o, "notification", 2);
    check(await o.evaluate(() => window.jQuery === undefined),
      "publishing without photos or jQuery keeps both incoming alerts and adds no new unread badge");
    await admin.locator(".review-row:visible").filter({hasText:"Campus Lodge"}).locator(".review-details").click();
    await admin.click('#reviewListing [data-decision="Approved"]');
    await admin.click("#confirmReview");
    await admin.waitForSelector("#reviewEmpty");
    await admin.waitForFunction(() => window.Room?.online);
    await guest.getByText("Campus Lodge", {exact:true}).waitFor();
    const existingPath = await guest.locator(".riq-card").filter({hasText:"Campus Lodge"}).getByText("View details").getAttribute("href");
    check((await u.request.get(existingPath)).status() === 404 &&
      (await u.request.get("/Home/FilterHostelsAjax")).status() === 403,
      "a fresh owner cannot load another owner's detail page or the student results panel");
    check(await post(u,"AddHostel",{...validListing, Name:"Maple Student House"}) === 200, "fresh owner submits their own hostel");
    await open(u,"/Home/ListerDashboard");
    await u.getByText("View details",{exact:true}).click();
    await u.waitForSelector(".rent-panel");
    check((await u.innerText("main")).includes("Maple Student House") && !/More hostels|Campus Lodge/.test(await u.innerText("main")),
      "pending preview shows only the fresh owner's own hostel");
    await capture(u,"owner-preview");
    await layout(u, "preview");
    const preview = await u.innerText("main");
    check((preview.match(/Wapda Town/g) || []).length === 1 && !preview.includes("About this hostel") &&
      !await u.locator(".open-photo").count(), "no repeated location, invented description or empty photo viewer");
    const freshId = Number(new URL(u.url()).pathname.split("/").at(-1));
    await admin.locator(".review-row:visible").filter({hasText:"Maple Student House"}).waitFor();
    await capture(admin,"hostel-review");
    await layout(admin, "dashboard");
    await decide("Hostel","Approved");
    await guest.getByText("Maple Student House",{exact:true}).waitFor();
    await u.locator(".rent-panel .riq-tag").filter({hasText:"Live"}).waitFor();
    check(await u.isVisible(".rent-panel"), "owner preview receives approval without reload");
    await u.reload();
    check(!/More hostels|Campus Lodge/.test(await u.innerText("main")) &&
      !(await (await o.request.get(existingPath)).text()).includes("Maple Student House"),
      "approved owner previews also exclude all recommendations");
    await Promise.all([open(s, "/"), open(guest, "/")]);
    await Promise.all([layout(s, "home"), layout(guest, "guest-home")]);
    await open(guest, existingPath);
    await layout(guest, "guest-details");
    await open(guest, "/Home/FinderHome");
    for (const visitor of [s, guest]) {
      const html = await (await visitor.request.get(existingPath)).text();
      check(html.includes("More hostels") && html.includes("Maple Student House"), "student and guest discovery retains approved recommendations");
    }
    await open(s, existingPath);
    await s.fill("#inqMsg", "Keep this question");
    check(await post(u,"DeleteHostel",{id:freshId})===200,"test owner withdraws their own listing");
    await u.waitForSelector("#unavailableListing");
    await s.getByText("Maple Student House", { exact:true }).waitFor({state:"detached"});
    check(await s.inputValue("#inqMsg") === "Keep this question" && !(await u.locator(".rent-panel").count()),
      "withdrawal updates recommendations without clearing the inquiry and closes the former owner preview");
    await admin.locator("#review-Hostel-"+freshId).waitFor({state:"detached"});
    await badge(o,"notification",3);
    check(await guest.isVisible(".riq-card"),"approve from full detail view publishes to students");
    await admin.click('[data-status="Approved"]');
    await admin.locator('.main-links a[href$="/Admin/Roommates"]').click();
    await admin.waitForFunction(() => window.Room?.online);
    await admin.click('.review-tabs [data-status="Approved"]');
    await admin.getByText("No live posts").waitFor();
    check(!await admin.locator(".review-row[data-kind=Hostel]").count(), "roommate section excludes hostels on the server");
    await admin.locator('.main-links a[href$="/Admin/Hostels"]').click();
    await admin.waitForFunction(() => window.Room?.online);
    check(await admin.isVisible(".review-row[data-kind=Hostel]") &&
      !await admin.locator(".review-row[data-kind=Roommate]").count(),"hostel section opens live when no approvals are pending");
    await open(o, existingPath);
    await decide("Hostel","Denied","No longer accepting residents");
    await o.locator(".rent-panel .review-note").filter({hasText:"No longer accepting residents"}).waitFor();
    await s.waitForSelector("#unavailableListing");
    check(!(await s.locator("#inquiryForm, .btn-save").count()) && await o.isVisible(".rent-panel"),
      "unpublishing hides stale student details and shows a private reason to the owner");
    await layout(s, "unavailable");
    await guest.getByText("Campus Lodge",{exact:true}).waitFor({state:"detached"});
    await badge(o,"notification",4);
    check(!(await guest.getByText("Campus Lodge").count()), "admin can filter and unpublish live content with a new author alert");
    await admin.locator('.main-links a[href$="/Admin"]').click();
    await admin.waitForFunction(() => window.Room?.online);
    await admin.click('.review-tabs [data-status="Pending"]');
    const newHostel = await post(o,"AddHostel",{...validListing,Name:"Garden Campus Lodge"});
    const newAd = await post(t,"AddRoommate",{University:"PUCIT",Area:"Model Town",Gender:"Girls",Budget:18500,Preferences:preferences});
    await badge(admin,"notification",2);
    await admin.waitForSelector('.review-tabs [data-status="Pending"] span:text-is("2")');
    check(newHostel===200 && newAd===200 && (await admin.locator(".review-row:visible").count())===2,
      "mixed pending queue and admin unread count both reach two");
    await admin.click("#bell");
    const dashboardStart = await admin.evaluate(() => performance.timeOrigin);
    await admin.locator('#noticeList .unread').filter({hasText:"Garden Campus Lodge"}).click();
    await admin.waitForSelector('.review-row[data-kind="Hostel"]:target');
    await badge(admin,"notification",1);
    check(await admin.evaluate(() => performance.timeOrigin) === dashboardStart,
      "dashboard notification opens its card in place even with a status filter");
    check((await admin.locator('.review-row:visible').count())===2 &&
      (await admin.textContent("#noticeList .unread")).includes(names.Finder[1]),
      "reading one submission leaves the other unread and both pending");
    await capture(admin,"review-overview");
    check((await admin.locator(".review-row:visible").first().getAttribute("data-kind")) === "Roommate",
      "most recent request is first across both types");
    for (const section of ["Hostels","Roommates"]) {
      await open(admin,"/Admin/"+section);
      const kind = section === "Hostels" ? "Hostel" : "Roommate";
      const origin = await admin.evaluate(()=>performance.timeOrigin);
      for (const status of ["Approved","Denied","Pending"]) {
        const btn = admin.locator('.review-tabs button[data-status="'+status+'"]');
        await btn.click();
        const expected = Number(await btn.locator("span").textContent());
        const shown = admin.locator(".review-row:visible");
        check((await btn.getAttribute("aria-pressed"))==="true" &&
          (await shown.count())===expected &&
          await shown.evaluateAll((els,[kind,status])=>els.every(e=>e.dataset.kind===kind && e.dataset.state===status),[kind,status]) &&
          await admin.evaluate(()=>performance.timeOrigin)===origin, section+" "+status+" filter changes results in place");
      }
      await layout(admin, "admin-" + section);
    }
    await open(admin,"/Admin");
    await admin.click('.review-tabs [data-status="Denied"]');
    await admin.click("#bell");
    await admin.locator("#noticeList .unread").click();
    await admin.waitForSelector('.review-row[data-kind="Roommate"]:target');
    await badge(admin,"notification",0);
    await layout(admin);
    const pendingAd = await admin.getAttribute('.review-row:visible[data-kind="Roommate"]',"data-id");
    const pendingHostel = await admin.getAttribute('.review-row:visible[data-kind="Hostel"]',"data-id");
    check(await post(t,"DeleteRoommate",{id:pendingAd})===200 && await post(o,"DeleteHostel",{id:pendingHostel})===200,
      "authors can withdraw pending submissions");
    await admin.waitForSelector("#reviewEmpty");
    check((await admin.textContent('[data-status="Pending"] span'))==="0","withdrawals clear the live review queue");
    await u.goto("/Home/Details/" + freshId);
    await u.click("#logoutForm button");
    check(await u.isVisible("#confirmAction"), "logout still asks for confirmation on a signed-in 404");
    await u.click("#cancelAction");
    await open(u, "/Identity/Account/Logout");
    await layout(u, "sign-out");
    if (secure) {
      check(sockets.length > 0 && sockets.every(url => url.startsWith("wss://localhost:")),
        "SignalR uses secure WebSockets for the entire HTTPS run");
      const cookies = await admin.context().cookies();
      check(cookies.some(c => c.name.startsWith("RoomKaroo.Identity") && c.secure && c.httpOnly),
        "Identity issues a secure, HTTP-only cookie on HTTPS");
    }
    check(report(), "screen, dialog, control and footer layouts");
    check(!errors.length, "no page or server errors");
    console.log(count + " passed");
  } finally {
    console.log("Browser errors", errors);
    await browser.close();
  }
}
main().catch((err) => {
  console.log(err.stack);
  process.exitCode = 1;
});
