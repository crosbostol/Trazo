import assert from "node:assert/strict";
import { mkdir } from "node:fs/promises";
import { fileURLToPath, pathToFileURL } from "node:url";
const { chromium } = await import(
  process.env.PLAYWRIGHT_MODULE
    ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
    : "playwright"
);
const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL || "msedge",
  headless: true,
});
const origin = "http://127.0.0.1:4173",
  root = fileURLToPath(new URL("../frontend/dist/", import.meta.url));
const out = fileURLToPath(new URL("../artifacts/fit-phase2/", import.meta.url));
await mkdir(out, { recursive: true });
function synthetic(kind) {
  const total = kind === "long" ? 7745 : kind === "short" ? 1273 : 2700;
  const pauses = kind === "long" ? [3240, 3467, 5999, 6002] : [];
  const seconds = Array.from({ length: total + 1 }, (_, i) => i).filter(
    (i) =>
      !(pauses.length && ((i > 3240 && i < 3467) || (i > 5999 && i < 6002))),
  );
  const segments = [],
    laps = [];
  let prev,
    cm = 0;
  const values = seconds.map((t) => {
    const phase = (t - 900) % 240;
    const sprint = kind === "intervals" && t >= 900 && t < 1920 && phase < 60;
    const walk =
      kind === "intervals"
        ? t >= 900 && t < 1920 && phase > 60 && phase < 132
        : t % 235 > 172;
    const mode = t < 6 ? "stand" : walk ? "walk" : "run";
    if (mode !== prev) {
      segments.push({ start: t, end: t, kind: mode });
      prev = mode;
    }
    segments.at(-1).end = t;
    const sin = Math.sin,
      jitter = sin(t / 5) + sin(t / 11) * 0.6 + sin(t / 1.83) * 0.4;
    const speed =
      t < 6
        ? 0
        : Math.round(
            (sprint ? 3940 : walk ? 1190 : 2210) +
              sin(t / 33) * 120 +
              jitter * 60,
          );
    const bpm = Math.round(
      97 +
        44 * (1 - Math.exp(-t / 160)) +
        sin(t / 128) * 6 +
        sin(t / 53) * 3 +
        jitter * 1.6 +
        (t >= 900 && t < 2100 && kind === "intervals"
          ? 24 * sin(((t - 904) / 240) * Math.PI * 2) + 12
          : 0),
    );
    cm += Math.round(speed / 10);
    return {
      bpm: t === 113 ? null : bpm,
      distanceCm: cm,
      speedMmS: speed,
      altitudeDm: Math.round(
        5800 + sin(t / 231) * 65 + sin(t / 60) * 22 + jitter,
      ),
      watts: walk ? 0 : Math.round(speed * 0.121 + jitter * 6),
      cadence128: Math.round(
        (sprint ? 188 : walk ? 107 : 158) * 128 + jitter * 190,
      ),
      field90: t < 365 ? null : t < 850 ? 0 : t < 1900 ? 1 : -1,
    };
  });
  for (const seg of segments) seg.timerMs = (seg.end - seg.start + 1) * 1000;
  if (kind === "intervals") {
    for (let i = 0; i < 5; i++) {
      const start = 900 + 240 * i;
      laps.push({
        start,
        end: start + 60,
        timerMs: 60000,
        step: 1,
        intensity: "interval",
        distanceCm: values[start + 60].distanceCm - values[start].distanceCm,
        avgBpm: 158 + i,
        avgWatts: 436 + i,
      });
      laps.push({
        start: start + 60,
        end: start + 240,
        timerMs: 180000,
        step: 2,
        intensity: "recovery",
        distanceCm: 30000,
        avgBpm: 144,
        avgWatts: 172,
      });
    }
  }
  return {
    seconds,
    ...Object.fromEntries(
      Object.keys(values[0]).map((key) => [key, values.map((v) => v[key])]),
    ),
    version: 1,
    timerMs: (seconds.length - 1) * 1000,
    elapsedSeconds: total,
    segments,
    laps,
    pauseEdges: pauses,
    heartZones: {
      lowerBounds: [102, 122, 142, 162, 183],
      timeMs: [143000, 840000, 1188000, 458000, 42000],
      belowMs: 29000,
    },
    powerZones: {
      lowerBounds: [306, 376, 423, 470, 541],
      timeMs: [480000, 619000, 380000, 280000, 30000],
      belowMs: 911000,
    },
  };
}
const id = "11111111-1111-1111-1111-111111111111",
  hash = "a".repeat(64);
try {
  for (const [width, kind] of [
    [390, "intervals"],
    [1440, "intervals"],
    [320, "long"],
    [768, "short"],
  ]) {
    const mobile = width < 600,
      ctx = await browser.newContext({
        viewport: { width, height: mobile ? 845 : 980 },
        isMobile: mobile,
        hasTouch: mobile,
        reducedMotion: "reduce",
      });
    const page = await ctx.newPage();
    page.setDefaultTimeout(6000);
    const errors = [];
    page.on("pageerror", (e) => errors.push(e.message));
    const s = synthetic(kind);
    let reads = 0,
      fail = kind === "short",
      legacy = false;
    await ctx.route("**/*", (route) => {
      const req = route.request(),
        url = new URL(req.url()),
        p = url.pathname;
      if (url.origin !== origin) {
        errors.push("External access");
        return route.abort();
      }
      if (!p.startsWith("/api/"))
        return route.fulfill({
          path:
            root + (/^\/assets\/[\w.-]+$/.test(p) ? p.slice(1) : "index.html"),
        });
      const json = (json) => route.fulfill({ json });
      if (p === "/api/auth/session")
        return json({ authenticated: true, csrfToken: "test" });
      if (p === "/api/database-info")
        return json({ database: "Prueba", isDemo: true });
      if (p === "/api/activities/" + id)
        return json({
          id,
          date: "2025-03-03",
          type: "Running",
          durationSeconds: s.timerMs / 1000,
          running: { laps: [] },
          exercises: [],
          fitHash: legacy ? null : hash,
          commune: "Santiago",
        });
      if (p === "/api/activities/fit/" + id) {
        reads++;
        assert.equal(req.headers()["x-fit-hash"], hash);
        if (fail) {
          fail = false;
          return route.fulfill({ status: 503 });
        }
        return json(s);
      }
      errors.push(p);
      return route.abort();
    });
    await page.goto(origin + "/activities/" + id);
    const button = (name) => page.getByRole("button", { name, exact: true });
    const toggle = page.locator(".fit-toggle");
    await toggle.waitFor();
    assert.equal(reads, 0);
    await toggle.click();
    if (kind === "short") await button("Reintentar").click();
    const panel = page.locator(".fit-panel");
    const slider = page.getByRole("slider", { name: "Muestra de carrera" });
    await slider.waitFor();
    await page.evaluate(() => document.fonts.ready);
    const check = async () =>
      assert.deepEqual(
        await page.evaluate(() =>
          [
            document.documentElement,
            ...document.querySelectorAll(
              ".fx-track,.fx-scrub,.fz-row,.fl-list button,.fx-switch",
            ),
          ]
            .filter((e) => e.scrollWidth > e.clientWidth + 1)
            .map((e) => [e.className, e.scrollWidth, e.clientWidth]),
        ),
        [],
      );
    await check();
    assert.equal(await page.locator(".fx-track").count(), 7);
    const move = async (i) => slider.fill(String(i));
    await move(113);
    assert.equal(
      await page.locator(".fx-track strong").nth(1).textContent(),
      "—",
    );
    const x = kind === "long" ? 3800 : kind === "short" ? 54 : 943;
    await move(s.seconds[x]);
    assert.equal(
      await page.locator(".fx-track strong").nth(1).textContent(),
      s.bpm[x] + " ppm",
    );
    assert.equal(
      new Set(
        await page
          .locator(".fx-marker")
          .evaluateAll((nodes) => nodes.map((n) => n.style.left)),
      ).size,
      1,
    );
    const shot = async (label) => {
      const old = page.viewportSize();
      const height = Math.ceil((await panel.boundingBox()).height) + 120;
      await page.setViewportSize({ width, height });
      await panel.evaluate((el) => el.scrollIntoView({ block: "start" }));
      await page.evaluate(() => document.activeElement.blur());
      await panel.screenshot({
        path: out + label + "-" + width + ".png",
        animations: "disabled",
      });
      await page.setViewportSize(old);
    };
    await shot("graficos");
    await slider.press("ArrowRight");
    assert.equal(await slider.inputValue(), String(s.seconds[x + 1]));
    const plot = page.locator(".fx-plot").first();
    if (mobile) await plot.tap({ position: { x: 105, y: 35 } });
    else await plot.click({ position: { x: 105, y: 35 } });
    assert.notEqual(await slider.inputValue(), String(s.seconds[x]));
    await button("Distancia").click();
    assert.equal(
      await button("Distancia").getAttribute("aria-pressed"),
      "true",
    );
    await button("Ampliar dos minutos").click();
    await button("Tiempo").click();
    assert.equal(
      Number(await slider.getAttribute("max")) -
        Number(await slider.getAttribute("min")),
      120,
    );
    await check();
    await button("Todo").click();
    await button("Tiempo").click();
    if (s.laps.length) {
      await page.getByRole("button", { name: /Pique 3/ }).click();
      assert.equal(
        Number(await slider.getAttribute("max")) -
          Number(await slider.getAttribute("min")),
        120,
      );
      await shot("pique");
      await button("Vueltas").click();
      await check();
      await shot("vueltas");
      await page.locator(".fl-list button").first().click();
      assert.equal(
        Number(await slider.getAttribute("max")) -
          Number(await slider.getAttribute("min")),
        60,
      );
    }
    await button("Zonas").click();
    assert.equal(await page.locator(".fz-row").count(), 12);
    await check();
    if (s.laps.length) await shot("zonas");
    await toggle.click();
    await toggle.click();
    await button("Gráficos").click();
    for (const name of [
      "ritmo",
      "impulso",
      "orbita",
      "pulso",
      "marea",
      "alba",
    ]) {
      await page.evaluate(
        (v) => (document.documentElement.dataset.theme = v),
        name,
      );
      await check();
    }
    assert.equal(reads, kind === "short" ? 2 : 1);
    if (width === 768) {
      s.distanceCm = s.distanceCm.map(() => null);
      s.bpm = s.bpm.map(() => null);
      s.powerZones = null;
      await page.reload();
      await toggle.click();
      await slider.waitFor();
      assert.equal(await button("Distancia").isDisabled(), true);
      assert.equal(await page.locator(".fx-track").count(), 6);
      await button("Zonas").click();
      await page.getByText("El FIT no incluye estas zonas.").waitFor();
    }
    if (width === 390) {
      legacy = true;
      await page.reload();
      await button("Adjuntar FIT").waitFor();
      assert.equal(await toggle.count(), 0);
      assert.equal(reads, 1);
    }
    assert.deepEqual(errors, []);
    console.log(
      "PASS",
      kind,
      width,
      "cursor, axes, zoom, zones, palette changes and read count",
      reads,
    );
    await ctx.close();
  }
} finally {
  await browser.close();
}
