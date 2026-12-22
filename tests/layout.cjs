const { join } = require("node:path");
const widths = [[320, 640], [390, 844], [576, 768], [768, 1024], [992, 720], [1200, 800], [1920, 1080], [1366, 768]];
const issues = [];
let cases = 0;

// Run in the browser at the current zoom and breakpoint.
function inspect() {
  const errors = [];
  const doc = document.documentElement;
  const box = el => el.getBoundingClientRect();
  const footer = box(document.querySelector("footer"));
  const main = box(document.querySelector("main"));
  if (doc.scrollWidth > innerWidth) errors.push("page overflow");
  if (main.bottom > footer.top + 1 || Math.abs(footer.bottom + scrollY - doc.scrollHeight) > 1 ||
      footer.height > 60 || footer.bottom + scrollY < innerHeight - 1) errors.push("footer placement " + JSON.stringify({
        main: main.bottom, top: footer.top, bottom: footer.bottom + scrollY,
        height: footer.height, document: doc.scrollHeight, viewport: innerHeight
      }));
  if ([...document.querySelectorAll("main h1")].filter(el => el.checkVisibility()).length !== 1) errors.push("missing or duplicate primary heading");
  const search = document.querySelector("#reviewSearch");
  if (search && box(search).width < 190) errors.push("admin search too narrow");
  const inbox = document.querySelector(".inbox-side");
  if (inbox && innerWidth < 768 && !inbox.closest(".thread-open") && box(inbox).height < 100)
    errors.push("conversation list collapsed");
  for (const el of document.querySelectorAll("button, .riq-input, .riq-link, .btn-dark-riq, .btn-outline-riq, .icon-action, .riq-card, .riq-box, .listing-row, dialog[open], .inbox-link")) {
    const {width, left, right} = box(el);
    if (!width || !el.checkVisibility()) continue;
    const label = el.id || el.classList[0] || el.tagName;
    if (left < -1 || right > innerWidth + 1) errors.push(label + " outside viewport");
    if (!el.matches("input,textarea,select") && el.scrollWidth > el.clientWidth + 2)
      errors.push(label + " clips content");
  }
  for (const el of document.querySelectorAll("input:not([type=hidden]),textarea,select,button")) {
    if (!el.checkVisibility() || el.labels?.length || el.innerText?.trim() || el.getAttribute("aria-label") ||
        el.getAttribute("aria-labelledby") || el.title) continue;
    errors.push((el.id || el.name || el.tagName) + " missing accessible name");
  }
  const ids = [...document.querySelectorAll("[id]")].map(el => el.id);
  if (ids.length !== new Set(ids).size) errors.push("duplicate HTML ids");
  for (const el of document.querySelectorAll("dialog[open], #notifications:not([hidden])")) {
    const {top, bottom} = box(el);
    if (top < -1 || bottom > innerHeight + 1) errors.push(el.id + " clipped vertically");
  }
  return [...new Set(errors)];
}

async function layout(page, name) {
  const label = name || new URL(page.url()).pathname;
  for (const [width, height] of widths) {
    await page.setViewportSize({width, height});
    await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => resolve())));
    const faults = await page.evaluate(inspect);
    for (const error of faults) issues.push(label + " " + width + "px " + error);
    cases++;
    if (name && process.env.ROOMIQ_SCREENSHOTS && ([390, 1366].includes(width) || (name === "edit-hostel" && width === 320))) {
      const path = join(process.env.ROOMIQ_SCREENSHOTS, name + "-" + width + ".jpg");
      const modal = await page.locator("dialog[open]").count();
      await page.screenshot({path, fullPage: !modal, quality: 84, animations: "disabled"});
    }
  }
}

function report() {
  console.log(cases + " responsive layout checks, " + issues.length + " issues");
  if (issues.length) console.log([...new Set(issues)].join("\n"));
  return !issues.length;
}

module.exports = {layout, report};
