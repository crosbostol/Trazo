// Local production build, synthetic files and intercepted HTTP only.
import assert from "node:assert/strict";
import { mkdir } from "node:fs/promises";
import { pathToFileURL, fileURLToPath } from "node:url";
import { sample } from "./fit-fixture.mjs";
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
const out = fileURLToPath(new URL("../artifacts/fit-phase1/", import.meta.url));
await mkdir(out, { recursive: true });
try {
  for (const width of [390, 320, 1440]) {
    const ctx = await browser.newContext({
      viewport: { width, height: 930 },
      isMobile: width < 500,
      hasTouch: width < 500,
    });
    const page = await ctx.newPage();
    page.setDefaultTimeout(7000);
    const errors = [];
    page.on("pageerror", (e) => errors.push(e.message));
    const saved = {
      id: "c0a47f6b-7b13-44f4-9023-37fcceda8a6f",
      date: "2025-03-03",
      type: "Running",
      durationSeconds: 121,
      notes: "Rodaje de prueba",
      running: { distanceKm: 0.25, averageHeartRate: 124, laps: [] },
      exercises: [],
    };
    const target = "/activities/" + saved.id;
    let posts = 0,
      matched = true;
    await ctx.route("**/*", (route) => {
      const req = route.request(),
        url = new URL(req.url()),
        p = url.pathname;
      if (url.origin !== origin) {
        errors.push("External request");
        return route.abort();
      }
      if (!p.startsWith("/api/"))
        return route.fulfill({
          path: fileURLToPath(
            new URL(
              "../frontend/dist/" +
                (/^\/assets\/[\w.-]+$/.test(p) ? p.slice(1) : "index.html"),
              import.meta.url,
            ),
          ),
        });
      function reply(json) {
        return route.fulfill({ json });
      }
      if (p === "/api/auth/session")
        return reply({ authenticated: true, csrfToken: "test" });
      if (p === "/api/database-info")
        return reply({ database: "Prueba", isDemo: true });
      if (p === "/api" + target) return reply(saved);
      if (p.startsWith("/api/activities/fit")) {
        const body = req.postDataJSON();
        assert.equal(req.headers()["x-csrf-token"], "test");
        assert.doesNotMatch(
          req.postData(),
          /serialNumber|positionLat|positionLong|123456789|987654321|test\.fit/i,
        );
        if (p.endsWith("matches"))
          return reply(
            matched
              ? [{ ...saved, distanceKm: 0.25, averageHeartRate: 124 }]
              : [],
          );
        posts++;
        assert.equal(body.targetId, matched ? saved.id : null);
        assert.equal(body.series.bpm[6], null);
        saved.fitHash = body.hash;
        saved.commune = body.commune;
        return reply({ id: saved.id });
      }
      return route.fulfill({ status: 404 });
    });
    const direct = width === 320;
    if (width === 1440) matched = false;
    await page.goto(origin + (direct ? target : "/import"));
    const select = async (sport) =>
      page
        .locator("input[type=file]")
        .setInputFiles({
          name: "test.fit",
          mimeType: "application/octet-stream",
          buffer: Buffer.from(sample(sport)),
        });
    await select("walking");
    await page.getByText(/Elige un FIT de una sola/).waitFor();
    await select("running");
    await page.getByLabel(/Comuna/).fill("Ñuñoa");
    if (!direct && matched) {
      await page.getByText("Es otra carrera").waitFor();
      assert.ok(
        await page
          .getByRole("button", { name: "Guardar carrera" })
          .isDisabled(),
      );
      await page.locator("input[name=target]").first().check();
    }
    const commit = page.getByRole("button", {
      name: matched ? "Confirmar y vincular" : "Guardar carrera",
    });
    await page.waitForFunction(() =>
      Array.from(document.querySelectorAll(".fit-actions .primary")).some(
        (b) => !b.disabled,
      ),
    );
    assert.equal(posts, 0);
    assert.ok(
      await page.evaluate(
        () => document.documentElement.scrollWidth <= innerWidth,
      ),
    );
    await page
      .locator(".fit-box")
      .evaluate((el) => el.scrollIntoView({ block: "start" }));
    await page.evaluate(() => document.activeElement.blur());
    await page
      .locator(".fit-box")
      .screenshot({
        path: out + "preview-" + width + ".png",
        animations: "disabled",
      });
    await commit.click();
    await page.getByText(/FIT vinculado/).waitFor();
    assert.equal(posts, 1);
    await page.goto(origin + "/import");
    matched = true;
    await select("running");
    await page.getByText("Abrir carrera").waitFor();
    assert.equal(posts, 1);
    assert.deepEqual(errors, []);
    console.log(
      "PASS FIT preview, privacy, confirmation, duplicate and layout at " +
        width,
    );
    await ctx.close();
  }
} finally {
  await browser.close();
}
