// Run against the built frontend only. Every request is intercepted locally.
import assert from "node:assert/strict";
import { mkdir } from "node:fs/promises";
import { fileURLToPath, pathToFileURL } from "node:url";
import path from "node:path";
const { chromium } = await import(
  process.env.PLAYWRIGHT_MODULE
    ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
    : "playwright"
);
const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL || "msedge",
  headless: true,
});
const origin = "http://127.0.0.1:4173";
const out = fileURLToPath(new URL("../artifacts/themes-3a/", import.meta.url));
const dist = fileURLToPath(new URL("../frontend/dist/", import.meta.url));

const themes = ["ritmo", "marea", "orbita", "pulso", "impulso", "alba"];
const patterns = {
  ritmo: ".rhythm-lanes",
  marea: ".tide",
  orbita: ".spiral",
  pulso: ".pulse",
  impulso: ".rise",
  alba: ".dawn",
};
const key = "trazo.appearance.v2";
const dashboard = {
  from: "2026-02-02",
  to: "2026-02-08",
  granularity: "day",
  sessions: 4,
  distanceKm: 18,
  paceSecondsPerKm: 370,
  averageHeartRate: 145,
  series: [4, 0, 6, 0, 3, 0, 5].map((distanceKm, i) => ({
    date: "2026-02-0" + (i + 2),
    distanceKm,
    sessions: distanceKm ? 1 : 0,
    paceSecondsPerKm: distanceKm ? 380 - i * 3 : null,
  })),
  latestActivity: {
    id: 1,
    type: "Running",
    date: "2026-02-08",
    durationSeconds: 1810,
    running: { distanceKm: 5, averagePaceSecondsPerKm: 362 },
  },
  activities: [],
};

// Resolve CSS variables through the browser, including color-mix results.
function checkColors() {
  const root = document.documentElement;
  const probe = document.createElement("div");
  document.body.append(probe);
  const ctx = document
    .createElement("canvas")
    .getContext("2d", { willReadFrequently: true });
  function color(name) {
    probe.style.color = "var(--" + name + ")";
    return getComputedStyle(probe).color;
  }
  function luminance(name) {
    ctx.fillStyle = color(name);
    ctx.fillRect(0, 0, 1, 1);
    const [r, g, b] = ctx.getImageData(0, 0, 1, 1).data.slice(0, 3);
    function linear(v) {
      v /= 255;
      return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
    }
    return 0.2126 * linear(r) + 0.7152 * linear(g) + 0.0722 * linear(b);
  }
  let minText = Infinity,
    minIcon = Infinity;
  function pair(fg, bg, threshold = 4.5) {
    const a = luminance(fg),
      b = luminance(bg);
    const ratio = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
    if (ratio < threshold)
      throw Error([root.dataset.theme, fg, bg, ratio].join(" "));
    if (threshold === 3) minIcon = Math.min(minIcon, ratio);
    else minText = Math.min(minText, ratio);
  }
  for (const bg of [
    "background",
    "panel",
    "surface-input",
    "surface-raised",
    "surface-hover",
  ]) {
    for (const fg of ["text", "text-muted", "accent"]) pair(fg, bg);
    pair("focus", bg, 3);
  }
  for (const fg of [
    "success",
    "warning",
    "error",
    "info",
    "strength",
    "walking",
  ])
    pair(fg, "panel");
  pair("error", "error-bg");
  pair("warning", "warning-bg");
  pair("text", "tooltip");
  pair("on-accent", "accent");
  pair("on-accent", "accent-hover");
  pair("control-border", "surface-input", 3);
  pair("chart-primary", "panel", 3);
  pair("chart-secondary", "panel", 3);
  for (const [selector, property, token] of [
    [".recharts-bar-rectangle path", "fill", "chart-primary"],
    [".recharts-line-curve", "stroke", "chart-secondary"],
    [".sidebar a.active svg", "color", "accent"],
    [".page-title .primary", "backgroundColor", "accent"],
    [".page-title .primary", "color", "on-accent"],
  ]) {
    const actual = getComputedStyle(document.querySelector(selector))[property];
    if (actual !== color(token))
      throw Error([selector, actual, color(token)].join(" "));
  }
  const light = document.querySelector(".ambient-pattern, .rhythm-lanes stop");
  const property = light.matches("stop") ? "stopColor" : "color";
  if (getComputedStyle(light)[property] !== color("light")) {
    throw Error("Background does not inherit the active palette");
  }
  probe.remove();
  return { minText, minIcon };
}

try {
  await mkdir(out, { recursive: true });
  for (const width of [390, 320, 1440]) {
    const height = width === 320 ? 568 : width === 390 ? 844 : 960;
    const context = await browser.newContext({
      viewport: { width, height },
      hasTouch: width < 500,
      isMobile: width < 500,
      reducedMotion: "no-preference",
    });
    const requests = [],
      errors = [];
    await context.route("**/*", (route) => {
      const url = new URL(route.request().url()),
        p = url.pathname;
      requests.push(p);
      if (url.origin !== origin) {
        errors.push("external request");
        return route.abort();
      }
      if (/^\/assets\/[\w.-]+$/.test(p))
        return route.fulfill({ path: path.join(dist, p) });
      if (p === "/api/auth/session")
        return route.fulfill({
          json: { authenticated: true, csrfToken: "test" },
        });
      if (p === "/api/database-info")
        return route.fulfill({
          json: { database: "Prueba local", isDemo: true },
        });
      if (p === "/api/dashboard") return route.fulfill({ json: dashboard });
      if (p !== "/") errors.push(p);
      return route.fulfill({ path: path.join(dist, "index.html") });
    });
    const page = await context.newPage();
    page.on("pageerror", (error) => errors.push(error.message));
    page.setDefaultTimeout(5000);
    const open = page.getByRole("button", { name: "Apariencia" });
    const dialog = page.getByRole("dialog");
    const toggle = page.getByRole("switch");
    const choose = (id) =>
      page.locator(".theme-options label[data-theme=" + id + "]").click();
    const customize = dialog.getByRole("button", {
      name: "Personalizar",
      exact: true,
    });
    const selectPalette = (id) =>
      dialog.locator(".palette-options label[data-theme=" + id + "]").click();
    const selectBackground = (id) =>
      dialog.locator(".backgrounds label:has(input[value=" + id + "])").click();
    const stored = () =>
      page.evaluate((k) => JSON.parse(localStorage.getItem(k)), key);
    const apply = () => dialog.getByText("Aplicar", { exact: true }).click();
    const theme = () => page.locator("html").getAttribute("data-theme");
    const screenshot = (name) =>
      page.screenshot({ path: path.join(out, name + "-" + width + ".png") });
    const idle = () =>
      page.waitForFunction(
        () =>
          document.documentElement.dataset.motion === "off" &&
          document.getAnimations().every((a) => a.playState !== "running"),
      );
    await page.goto(origin);
    await page.locator(".recharts-line-curve").waitFor({ state: "attached" });
    await page.evaluate(() => document.fonts.ready);
    assert.equal(await theme(), "ritmo");
    await open.focus();
    await page.keyboard.press("Enter");
    await page.keyboard.press("Tab");
    assert.equal(
      await page.evaluate(() => document.activeElement.textContent),
      "Temas",
    );
    await page.keyboard.press("Tab");
    assert.equal(
      await page.evaluate(() => document.activeElement.textContent),
      "Personalizar",
    );
    await page.keyboard.press("Tab");
    assert.equal(
      await page.evaluate(() => document.activeElement.value),
      "ritmo",
    );
    await page.keyboard.press("ArrowRight");
    assert.equal(await theme(), "marea");
    await page.keyboard.press("Escape");
    assert.equal(await theme(), "ritmo");
    assert.ok(
      await open.evaluate((button) => button === document.activeElement),
    );
    await open.click();
    await choose("orbita");
    await toggle.click();
    await idle();
    await screenshot("selector");
    const bounds = await dialog.boundingBox();
    if (width < 500) assert.ok(Math.abs(bounds.y + bounds.height - height) < 1);
    assert.ok(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth));
    await dialog.getByRole("button", { name: "Ver tema en el diario" }).click();
    const compact = await dialog.boundingBox();
    assert.ok(compact.height < 100 && compact.y > height / 2);
    await screenshot("preview");
    await dialog.getByRole("button", { name: "Volver a los temas" }).click();
    assert.equal(await theme(), "orbita");
    await dialog.getByText("Cancelar").click();
    assert.equal(await theme(), "ritmo");
    assert.equal(await page.evaluate(() => localStorage.length), 0);
    await open.click();
    await customize.click();
    await page.keyboard.press("Tab");
    await page.keyboard.press("ArrowRight");
    assert.equal(await theme(), "marea");
    await page.keyboard.press("Tab");
    await page.keyboard.press("ArrowLeft");
    assert.equal(await page.locator(patterns.alba).count(), 1);
    assert.equal(await theme(), "marea");
    await selectBackground("pulso");
    await page.waitForTimeout(350);
    assert.ok(await dialog.evaluate((el) => el.scrollWidth <= el.clientWidth));
    const legend = dialog.locator(".palette-options legend span");
    assert.equal(await legend.innerText(), "Azul");
    assert.ok(
      await legend.evaluate((el) => {
        const text = getComputedStyle(el);
        return (
          text.backgroundColor === "rgba(0, 0, 0, 0)" &&
          text.display === "inline"
        );
      }),
    );
    await screenshot("customize");
    await dialog.getByRole("button", { name: "Ver tema en el diario" }).click();
    await screenshot("custom-preview");
    await page.keyboard.press("Escape");
    assert.equal(await theme(), "ritmo");
    assert.equal(await page.locator(patterns.ritmo).count(), 1);
    assert.equal(await stored(), null);
    const baseline = requests.length;
    let minText = Infinity,
      minIcon = Infinity,
      maxRunning = 0;
    for (const id of themes) {
      await open.click();
      await choose(id);
      await apply();
      assert.equal(await theme(), id);
      await page.waitForTimeout(550);
      assert.equal(await page.locator(".rhythm-backdrop").count(), 1);
      const running = await page
        .locator(".rhythm-backdrop")
        .evaluate(
          (el) =>
            el
              .getAnimations({ subtree: true })
              .filter((a) => a.playState === "running").length,
        );
      assert.ok(running > 0 && running <= 6);
      maxRunning = Math.max(maxRunning, running);
      assert.ok(
        await page.evaluate(
          () => document.documentElement.scrollWidth <= innerWidth,
        ),
      );
      const metrics = await page.evaluate(checkColors);
      minText = Math.min(minText, metrics.minText);
      minIcon = Math.min(minIcon, metrics.minIcon);
      await screenshot(id);
    }
    // Exercise the real selector for every pair, including the six presets.
    for (const palette of themes) {
      for (const background of themes) {
        await open.click();
        await customize.click();
        await selectPalette(palette);
        await selectBackground(background);
        assert.equal(await theme(), palette);
        assert.equal(await page.locator(patterns[background]).count(), 1);
        assert.ok(
          await dialog.locator(".backgrounds .swatch").evaluateAll((icons) => {
            const primary = getComputedStyle(
              document.querySelector(".page-title .primary"),
            );
            const accent = primary.getPropertyValue("--accent");
            return (
              icons.length === 6 &&
              icons.every(
                (icon) =>
                  getComputedStyle(icon).getPropertyValue("--accent") ===
                  accent,
              )
            );
          }),
        );
        await apply();
        assert.deepEqual(await stored(), {
          version: 2,
          palette,
          background: { kind: "preset", id: background },
          paused: false,
        });
        await page.waitForTimeout(500);
        assert.equal(await page.locator(".rhythm-backdrop").count(), 1);
        assert.equal(await page.locator(patterns[background]).count(), 1);
        assert.ok(
          await page.evaluate(
            () => document.documentElement.scrollWidth <= innerWidth,
          ),
        );
        const { minText: text, minIcon: icon } =
          await page.evaluate(checkColors);
        minText = Math.min(minText, text);
        minIcon = Math.min(minIcon, icon);
        await screenshot(palette + "-" + background);
      }
      console.log(width, palette, "6 backgrounds passed");
    }
    assert.deepEqual(requests.slice(baseline), []);
    await page.evaluate(() => {
      Object.defineProperty(document, "hidden", {
        value: true,
        configurable: true,
      });
      document.dispatchEvent(new Event("visibilitychange"));
    });
    await idle();
    await page.evaluate(() => {
      delete document.hidden;
      document.dispatchEvent(new Event("visibilitychange"));
    });
    await page.waitForFunction(
      () => document.documentElement.dataset.motion === "on",
    );
    await open.click();
    await customize.click();
    await selectBackground("ritmo");
    await toggle.click();
    await apply();
    await page.reload();
    await open.waitFor();
    await idle();
    assert.equal(await theme(), "alba");
    assert.equal(await page.locator(patterns.ritmo).count(), 1);
    await open.click();
    assert.equal(await customize.getAttribute("aria-pressed"), "true");
    await selectPalette("pulso");
    await selectBackground("orbita");
    await dialog.getByText("Cancelar").click();
    assert.equal(await theme(), "alba");
    assert.equal(await page.locator(patterns.ritmo).count(), 1);
    await open.click();
    assert.ok(await toggle.isChecked());
    await toggle.click();
    await apply();
    await page.emulateMedia({ reducedMotion: "reduce" });
    await idle();
    await open.click();
    assert.ok(await toggle.isDisabled());
    await dialog.getByRole("button", { name: "Temas", exact: true }).click();
    await choose("pulso");
    assert.equal(await page.locator(patterns.pulso).count(), 1);
    await apply();
    await idle();
    await page.getByRole("button", { name: "Sesiones", exact: true }).click();
    const bar = page.locator(".recharts-bar-rectangle path").first();
    await bar.waitFor();
    await bar.hover();
    await page.locator(".recharts-default-tooltip").first().waitFor();
    await screenshot("tooltip");
    await idle();
    await page.evaluate((k) => localStorage.setItem(k, "invalid"), key);
    await page.reload();
    await open.waitFor();
    assert.equal(await theme(), "ritmo");
    await page.evaluate((k) => {
      localStorage.removeItem(k);
      localStorage.setItem(
        "trazo.appearance.v1",
        JSON.stringify({ theme: "orbita", paused: true }),
      );
    }, key);
    await page.reload();
    await open.waitFor();
    assert.equal(await theme(), "orbita");
    assert.equal(await page.locator(patterns.orbita).count(), 1);
    assert.equal(await stored(), null);
    await open.click();
    await customize.click();
    await selectPalette("ritmo");
    await apply();
    assert.deepEqual(await stored(), {
      version: 2,
      palette: "ritmo",
      background: { kind: "preset", id: "orbita" },
      paused: true,
    });
    await page.reload();
    await open.waitFor();
    assert.equal(await theme(), "ritmo");
    assert.equal(await page.locator(patterns.orbita).count(), 1);
    await page.addInitScript(() =>
      Object.defineProperty(window, "localStorage", {
        get() {
          throw Error("Blocked");
        },
      }),
    );
    await page.reload();
    await open.click();
    await choose("marea");
    await apply();
    await page.locator(".theme-notice").waitFor();
    assert.equal(await theme(), "marea");
    assert.deepEqual(errors, []);
    console.log({ width, minText, minIcon, maxRunning });
    await context.close();
  }
} finally {
  await browser.close();
}
