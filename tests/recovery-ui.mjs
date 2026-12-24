// Only the built-in encrypted synthetic fixture can be selected by this runner.
import assert from "node:assert/strict";
import { mkdir } from "node:fs/promises";
import { pathToFileURL } from "node:url";
import { withRecovery } from "./recovery-host.mjs";
import { testPassword } from "./auth-client.mjs";

const { chromium } = await import(
  process.env.PLAYWRIGHT_MODULE
    ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
    : "playwright"
);
const out = "artifacts/recovery-f1";
await mkdir(out, { recursive: true });
await withRecovery(async (base) => {
  const browser = await chromium.launch({
    headless: true,
    channel: process.env.PLAYWRIGHT_CHANNEL || "msedge",
  });
  try {
    const page = await browser.newPage({
      viewport: { width: 390, height: 844 },
      timezoneId: "America/Santiago",
      reducedMotion: "reduce",
      serviceWorkers: "block",
      acceptDownloads: false,
    });
    page.setDefaultTimeout(15000);
    const errors = [];
    page.on("pageerror", (error) => errors.push(error.name));
    page.on("response", (res) => {
      if (res.status() >= 400) errors.push(res.status());
    });
    await page.route("**/*", (route) => {
      const req = route.request();
      const url = new URL(req.url());
      if (
        url.origin !== base ||
        (req.method() !== "GET" &&
          !(
            req.method() === "POST" &&
            ["/api/auth/login", "/api/auth/logout"].includes(url.pathname)
          ))
      ) {
        errors.push("unexpected request");
        return route.abort();
      }
      return route.continue();
    });
    async function checkNotice() {
      const banner = page.locator("#recovery-notice");
      assert.match(await banner.innerText(), /Solo lectura/);
      assert.match(await banner.innerText(), /Datos sintéticos/);
      const box = await banner.boundingBox();
      assert.equal(box.y, 0);
      assert.ok(
        await page.evaluate(
          () =>
            document.documentElement.scrollWidth <= innerWidth &&
            Boolean(
              document
                .elementFromPoint(innerWidth / 2, 10)
                ?.closest("#recovery-notice"),
            ),
        ),
      );
      assert.equal(
        await page
          .locator(
            'a[href="/import"]:visible, a[href="/activities/new"]:visible, .delete-area:visible, .body-layout form:visible',
          )
          .count(),
        0,
      );
    }
    const capture = async (name) => {
      await page.evaluate(() => document.fonts.ready);
      await checkNotice();
      await page.screenshot({
        path: out + "/" + name + ".png",
        timeout: 30000,
        animations: "disabled",
      });
    };
    const link = (name) =>
      page.getByRole("link", { name, exact: true }).first();
    await page.goto(base);
    const password = page.getByLabel("Contraseña", { exact: true });
    await password.waitFor();
    await capture("login");
    await password.fill(testPassword);
    await page.getByRole("button", { name: "Entrar" }).click();
    await page.locator(".stats-grid").waitFor();
    assert.match(
      await page.locator(".stat-value").first().innerText(),
      /^3\s*sesiones/,
    );
    await capture("resumen-movil");
    await link("Actividades").click();
    await page.locator(".activity-name").first().waitFor();
    await checkNotice();
    const entries = await page
      .locator(".activity-name")
      .evaluateAll((links) => links.map((a) => a.pathname));
    assert.equal(new Set(entries).size, 3);
    for (const path of new Set(entries)) {
      await page.goto(base + path);
      await page.locator(".subjective").waitFor();
      await page.evaluate(() => window.scrollTo(0, document.body.scrollHeight));
      await checkNotice();
    }
    await link("Cuerpo").click();
    await page.locator(".chart-summary").filter({ hasText: "70,5" }).waitFor();
    await capture("cuerpo");
    await link("Progreso").click();
    await page.getByLabel("Ejercicio", { exact: true }).selectOption("Press");
    await page.getByRole("heading", { name: "Historial · Press" }).waitFor();
    assert.match(
      await page.locator(".progress-session").first().innerText(),
      /200/,
    );
    await checkNotice();
    await link("Resumen").click();
    await link("Ver evolución").click();
    await page.locator(".ev-summary").waitFor();
    assert.equal(
      await page.locator(".ev-numbers strong").first().innerText(),
      "3",
    );
    for (const [width, height] of [
      [320, 568],
      [390, 844],
      [768, 1024],
      [1440, 900],
    ]) {
      await page.setViewportSize({ width, height });
      await page.evaluate(() => window.scrollTo(0, 0));
      await checkNotice();
    }
    await capture("evolucion-escritorio");
    await page.getByLabel("Métrica semanal").selectOption("Carga");
    await page.getByLabel("Detalle de fuerza").check();
    const applied = page.waitForResponse(
      (r) =>
        r.url().includes("/api/analytics?") &&
        r.url().includes("includeStrength=true"),
    );
    await page.getByRole("button", { name: "Aplicar", exact: true }).click();
    const details = (await (await applied).json()).strength;
    assert.equal(details.exerciseCount, 1);
    assert.equal(details.exercises[0].volumeKg, 200);
    await link("Resumen").click();
    await page.locator(".stats-grid").waitFor();
    await capture("resumen-escritorio");
    await page.locator(".logout-button").click();
    await password.waitFor();
    await checkNotice();
    assert.deepEqual(errors, []);
    console.log(
      "PASS login, dashboard, all details, body, strength, evolution and logout; 4 widths; 5 synthetic screenshots",
    );
  } finally {
    await browser.close();
  }
});
