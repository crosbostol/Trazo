// Run after building frontend and AnalyticsChecks (Release). No live backend.
import assert from "node:assert/strict";
import path from "node:path";
import { mkdir, writeFile } from "node:fs/promises";
import { execFileSync } from "node:child_process";
import { fileURLToPath, pathToFileURL } from "node:url";
import { dashboardPage, origin } from "./theme-browser.mjs";
import { presets } from "../frontend/src/themes/preference.ts";
import { createLayer } from "../frontend/src/themes/procedural/design.ts";

const root = fileURLToPath(new URL("../", import.meta.url));
const dist = path.join(root, "frontend/dist");
const reports = JSON.parse(
  execFileSync(
    process.env.DOTNET_HOST_PATH || "dotnet",
    [
      path.join(
        root,
        "tests/AnalyticsChecks/bin/Release/net10.0/AnalyticsChecks.dll",
      ),
      "--ui-fixtures",
    ],
    { encoding: "utf8", maxBuffer: 5000000 },
  ),
);
const out = path.join(root, "artifacts/evolution-5");
await mkdir(out, { recursive: true });
const { chromium } = await import(
  process.env.PLAYWRIGHT_MODULE
    ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
    : "playwright"
);
const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL || "msedge",
  headless: true,
});
const fitOut = path.join(root, "artifacts/fit-phase3");
await mkdir(fitOut, { recursive: true });
const shots = [];
try {
  for (const [index, width] of [1440, 390, 320, 430, 768, 1920].entries()) {
    const { page, context, errors, requests } = await dashboardPage(
      browser,
      width,
      dist,
    );
    const palette = presets[index].id;
    const bg = presets[(index + 2) % 6].id;
    const calls = [];
    const custom = index === 1;
    await page.clock.setFixedTime(new Date("2026-12-20T15:00:00Z"));
    await page.addInitScript(
      ({ palette, bg, custom, layer }) => {
        const id = "00000000-0000-4000-8000-000000000001";
        localStorage.setItem(
          "trazo.designs.v1",
          JSON.stringify([
            {
              id,
              name: "Curva",
              design: {
                schemaVersion: 1,
                generatorVersion: 1,
                layers: [layer],
              },
            },
          ]),
        );
        localStorage.setItem(
          "trazo.appearance.v2",
          JSON.stringify({
            version: 2,
            palette,
            paused: false,
            background: custom
              ? { kind: "custom", id }
              : { kind: "preset", id: bg },
          }),
        );
      },
      { palette, bg, custom, layer: createLayer("rose") },
    );
    // Observe the AbortSignal passed to fetch directly. Intercepted responses can
    // remain paused in Playwright even after the browser has cancelled a fetch.
    await page.addInitScript(() => {
      const fetch = window.fetch.bind(window);
      window.abortedAnalytics = [];
      window.fetch = (url, options) => {
        if (String(url).startsWith("/api/analytics?"))
          options?.signal?.addEventListener("abort", () =>
            window.abortedAnalytics.push(String(url)),
          );
        return fetch(url, options);
      };
    });
    let mode = "",
      release,
      notice;
    let strengthReads = 0;
    await page.route(origin + "/api/strength/exercises", (route) => {
      strengthReads++;
      return route.fulfill({ json: [] });
    });
    await page.route(origin + "/api/activities/*", (route) =>
      route.fulfill({
        json: {
          id: route.request().url().split("/").at(-1),
          date: "2026-12-16",
          type: "Strength",
          durationSeconds: 2100,
          exercises: [
            {
              id: "press",
              exerciseName: "Press / tríceps",
              order: 1,
              sets: [
                { id: "a", setNumber: 1, reps: 8, weightKg: 23 },
                { id: "b", setNumber: 2, reps: 5, weightKg: null },
                { id: "c", setNumber: 3, reps: 4, weightKg: 0 },
              ],
            },
          ],
        },
      }),
    );
    await page.route(origin + "/api/analytics**", async (route) => {
      const params = new URL(route.request().url()).searchParams;
      calls.push(params.toString());
      const k = params.has("includeStrength")
        ? "strength"
        : ({
            "2026-12-20": "first",
            "2026-12-07": "partial",
            "2026-07-06": "extended",
          }[params.get("from")] ?? "full");
      if (mode === "fit" || mode === "sparse")
        return route.fulfill({ json: reports[mode] });
      if (mode === "slow")
        await new Promise((resolve) => {
          release = resolve;
          notice();
        });
      if (mode === "limit")
        return route.fulfill({
          status: 422,
          json: { code: "analytics_limit" },
        });
      return route.fulfill({ json: reports[mode === "empty" ? "empty" : k] });
    });
    const capture = async (key) => {
      await page.evaluate(() => document.fonts.ready);
      assert.ok(
        await page.evaluate(
          () => document.documentElement.scrollWidth <= innerWidth,
        ),
        key + " page overflow",
      );
      const filename =
        width +
        "-" +
        (await page.locator("html").getAttribute("data-theme")) +
        "-" +
        key +
        ".png";
      await page.screenshot({
        path: path.join(out, filename),
        animations: "disabled",
      });
      shots.push(filename);
    };
    await page.goto(origin);
    const link = page.getByRole("link", { name: "Ver evolución" });
    await link.waitFor();
    assert.equal(calls.length, 0);
    if (index === 1) await capture("entrada");
    await link.click();
    await page.locator(".ev-summary").waitFor();
    assert.equal(calls.length, 1);
    assert.equal(calls[0], "from=2026-09-28&to=2026-12-20");
    assert.equal(await page.locator(".sidebar nav a").count(), 5);
    if (custom) await page.locator(".procedural-pattern").waitFor();
    assert.equal(
      await page.locator("html").getAttribute("data-theme"),
      palette,
    );
    const show = async (locator, key) => {
      await locator.evaluate((el) => el.scrollIntoView({ block: "start" }));
      await capture(key);
    };
    await capture("resumen");
    if (index < 3) await show(page.locator(".ev-summary"), "semanas");
    await page.getByLabel("Métrica semanal").selectOption("Carga");
    await page.getByLabel("Semana anterior").click();
    const pace = page.locator('[data-code="run.pace"]');
    assert.equal(await page.locator(".ev-explain").count(), 0);
    await pace.locator("summary").first().click();
    await pace.locator(".ev-explain").waitFor();
    await pace.evaluate((el) => el.scrollIntoView({ block: "start" }));
    assert.match(await pace.innerText(), /Mediana de cambios/);
    assert.match(
      await pace.locator(".ev-proof a").first().getAttribute("href"),
      /^\/activities\//,
    );
    if (index < 2) await capture("evidencia");
    assert.equal(calls.length, 1);
    if (index === 1) {
      await page
        .getByRole("button", { name: "Apariencia", exact: true })
        .click();
      const dialog = page.getByRole("dialog");
      await dialog.locator('.palette-options label[data-theme="alba"]').click();
      await dialog.getByText("Aplicar", { exact: true }).click();
      await page
        .locator('html[data-theme="alba"] .procedural-pattern')
        .waitFor();
      assert.equal(
        await page.getByLabel("Métrica semanal").inputValue(),
        "Carga",
      );
      assert.ok(await pace.locator(".ev-explain").isVisible());
      assert.equal(calls.length, 1);
      await show(page.locator(".ev-summary"), "personalizado");
    }
    const heading = (text) =>
      page.locator(".ev-journal > details > summary").filter({ hasText: text });
    await heading("Carga y días").click();
    const breaks = page.getByLabel("Pausas entre registros");
    await page
      .getByRole("combobox", { name: "Historial", exact: true })
      .selectOption("run");
    await breaks.selectOption({ index: 1 });
    if (index < 2) await show(heading("Carga y días"), "pausa");
    await heading("Carga y días").click();
    await heading("Cobertura").click();
    assert.match(
      await page.locator(".ev-coverage").innerText(),
      /FC media de carrera/,
    );
    if (index < 2) await show(heading("Cobertura"), "cobertura");
    await heading("Cobertura").click();
    assert.equal(await page.locator(".ev-goal").count(), 4);
    await page.locator(".ev-goals summary").click();
    if (index < 2) await show(page.locator(".ev-goals"), "objetivos");
    assert.equal(calls.length, 1);
    if (index < 3) {
      const apply = page.getByRole("button", { name: "Aplicar", exact: true });
      await page.getByRole("button", { name: "Personalizado" }).click();
      await page.getByLabel("Desde", { exact: true }).fill("2024-01-01");
      assert.ok(await apply.isDisabled());
      await page.getByLabel("Desde", { exact: true }).fill("2026-12-07");
      assert.equal(calls.length, 1);
      await apply.click();
      await page
        .locator('[data-code="run.pace"] .ev-needs')
        .first()
        .waitFor({ state: "attached" });
      assert.match(
        await page
          .locator('[data-code="run.pace"] .ev-needs')
          .first()
          .textContent(),
        /3 de 6 · faltan 3/,
      );
      await page.getByLabel("Desde", { exact: true }).fill("2026-12-20");
      await apply.click();
      await page
        .locator(".ev-numbers")
        .getByText("1", { exact: true })
        .first()
        .waitFor();
      await show(page.locator(".ev-highlights").first(), "primera");
      assert.match(
        await page.locator(".ev-highlights").first().innerText(),
        /faltan/,
      );
      mode = "empty";
      await page.getByRole("button", { name: "12 semanas" }).click();
      await apply.click();
      await page.locator(".ev-empty a[href='/import']").waitFor();
      if (index === 1) await capture("vacio");
      mode = "limit";
      await page.getByRole("button", { name: "24 semanas" }).click();
      await apply.click();
      await page.getByText(/Hay demasiados registros/).waitFor();
      mode = "";
      await page.getByText("Reintentar").click();
      await page.locator(".ev-summary").waitFor();
      assert.equal(await page.locator(".ev-plot button").count(), 24);
      mode = "slow";
      const started = new Promise((resolve) => {
        notice = resolve;
      });
      await page.getByRole("button", { name: "12 semanas" }).click();
      await apply.click();
      await started;
      const before = await page.evaluate(() => window.abortedAnalytics.length);
      mode = "";
      await page.getByLabel("Detalle de fuerza").check();
      await apply.click();
      await page.waitForFunction(
        (n) => window.abortedAnalytics.length > n,
        before,
      );
      assert.equal(
        await page.evaluate(() => window.abortedAnalytics.at(-1)),
        "/api/analytics?" + calls[6],
      );
      release();
      await page.locator(".ev-summary").waitFor();
      assert.equal(calls.length, 8);
      assert.ok(calls.at(-1).includes("includeStrength=true"));
      await heading("Sesiones de fuerza").click();
      const history = page.getByRole("link", {
        name: /Historial completo de Press/,
      });
      assert.equal(
        new URL(await history.getAttribute("href"), origin).searchParams.get(
          "exercise",
        ),
        "Press / tríceps",
      );
      if (index < 2) await show(heading("Sesiones de fuerza"), "fuerza");
      assert.equal(calls.length, 8);
      assert.equal(strengthReads, 0);
      if (index === 1) {
        await page
          .locator('.ev-journal .ev-entry a[href^="/activities/"]')
          .first()
          .click();
        await page.getByText("Peso sin registrar", { exact: true }).waitFor();
        await page.getByText("0 kg", { exact: true }).waitFor();
        await page
          .getByRole("link", { name: "Ver progreso de Press / tríceps" })
          .click();
      } else await history.click();
      await page.getByText(/Aún no hay ejercicios/).waitFor();
      assert.equal(strengthReads, 1);
      assert.equal(
        new URL(page.url()).searchParams.get("exercise"),
        "Press / tríceps",
      );
      assert.equal(calls.length, 8);
    }
    const panel = page.locator(".fe");
    assert.equal(await panel.count(), 0);
    const readCount = calls.length;
    mode = "fit";
    await page.goto(origin);
    await page.getByRole("link", { name: "Ver evolución" }).click();
    await panel.waitFor();
    await page.evaluate(() => document.fonts.ready);
    const choose = async (name, expected, key) => {
      await panel.getByRole("button", { name }).click();
      assert.match(await panel.locator(".fe-body").innerText(), expected);
      assert.ok(
        await page.evaluate(
          () => document.documentElement.scrollWidth <= innerWidth,
        ),
      );
      assert.ok(
        await panel.evaluate((el) =>
          [el, ...el.querySelectorAll("button, .fe-bars")].every(
            (n) => n.scrollWidth <= n.clientWidth + 1,
          ),
        ),
      );
      if (key && index < 3)
        await panel.screenshot({
          path: path.join(fitOut, key + "-" + width + ".png"),
          animations: "disabled",
        });
    };
    await choose(/Recuperación/, /5 de 5 piques/, "recuperacion");
    assert.match(await panel.innerText(), /3 de 6 sesiones · faltan 3/);
    await panel
      .getByText("Ver carreras de referencia", { exact: true })
      .click();
    assert.equal(await panel.locator("details[open] a").count(), 3);
    await choose(/Regularidad/, /Distancias en esfuerzos/, "regularidad");
    await choose(/Deriva cardíaca/, /140 → 146 ppm/, "deriva");
    await choose(/Carrera continua/, /sin parar/);
    await choose(/Eficiencia/, /3 de 6 pares · faltan 3/);
    await choose(/Zonas cardíacas/, /otras zonas · 1/, "zonas");
    assert.equal(calls.length, readCount + 1);
    mode = "sparse";
    await page.getByRole("button", { name: "24 semanas" }).click();
    await page.getByRole("button", { name: "Aplicar", exact: true }).click();
    await panel.getByText("1 FIT", { exact: true }).waitFor();
    await choose(/Deriva cardíaca/, /0 de 6 sesiones · faltan 6/, "inicio");
    await choose(/Zonas cardíacas/, /no incluyen/);
    assert.equal(calls.length, readCount + 2);
    assert.ok(!requests.some((p) => p.startsWith("/api/activities/fit")));
    assert.ok(!requests.includes("/api/strength/progress"));
    assert.deepEqual(errors, []);
    await context.close();
    console.log("PASS", width, palette, calls.length);
  }
  await writeFile(
    path.join(out, "index.html"),
    '<!doctype html><meta charset="utf-8"><title>Trazo · Evolución</title><style>body{background:#111;color:white;font:16px system-ui}img{max-width:100%}figure{margin:30px auto;max-width:1300px}</style>' +
      shots
        .map(
          (file) =>
            "<figure><figcaption>" +
            file +
            '</figcaption><img src="' +
            file +
            '"></figure>',
        )
        .join(""),
  );
} finally {
  await browser.close();
}
