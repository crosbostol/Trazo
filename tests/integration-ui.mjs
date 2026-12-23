// Run from the repository root after building frontend and IntegrationHost (Release).
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { mkdir, writeFile } from "node:fs/promises";
import { createInterface } from "node:readline";
import { pathToFileURL } from "node:url";
import {
  AuthClient,
  checkAuth,
  testPassword,
  testPasswordHash,
} from "./auth-client.mjs";
import { walkingExample } from "./walking-checks.mjs";
import { santiagoToday } from "../frontend/src/dashboardPeriod.ts";

const { chromium } = await import(
  process.env.PLAYWRIGHT_MODULE
    ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
    : "playwright"
);
const out = "artifacts/integration-6";
await mkdir(out, { recursive: true });

async function withHost(check, args = []) {
  const server = spawn(
    process.env.DOTNET_HOST_PATH || "dotnet",
    ["tests/IntegrationHost/bin/Release/net10.0/IntegrationHost.dll", ...args],
    {
      windowsHide: true,
      stdio: ["pipe", "pipe", "inherit"],
      env: {
        ...process.env,
        Auth__PasswordHash: testPasswordHash,
        Logging__LogLevel__Default: "Error",
      },
    },
  );
  const lines = createInterface({ input: server.stdout });
  const exit = once(server, "exit");
  const timer = setTimeout(() => server.kill(), 30000);
  try {
    for await (const line of lines) {
      const ready = /^READY (http:\/\/127\.0\.0\.1:\d+)\/$/.exec(line);
      if (!ready) continue;
      clearTimeout(timer);
      return await check(ready[1]);
    }
    throw new Error("The local integration API did not start");
  } finally {
    clearTimeout(timer);
    server.stdin.end();
    const stop = setTimeout(() => server.kill(), 5000);
    try {
      await exit;
    } finally {
      clearTimeout(stop);
    }
  }
}

// Optional local HTTP benchmark. The provider is deliberately not used to estimate SQL or Cosmos performance.
if (process.argv.includes("--measure")) {
  let reference;
  for (const size of [100, 1000, 10000]) {
    await withHost(
      async (base) => {
        const client = new AuthClient(base);
        await client.session();
        assert.equal((await client.login()).status, 200);
        const times = [];
        for (let i = 0; i < 12; i++) {
          const start = performance.now();
          const response = await client.fetch(
            "/api/analytics?from=2025-10-13&to=2026-01-04",
          );
          const body = await response.text();
          if (i >= 3) times.push(performance.now() - start);
          assert.equal(response.status, 200);
          assert.equal(JSON.parse(body).totals.sessions, 60);
          assert.doesNotMatch(body, /fixture-private-text|rawPayload/);
          reference ??= body;
          assert.ok(body === reference, "Older history changed the report");
        }
        console.log({
          stored: size,
          sessions: 60,
          bytes: Buffer.byteLength(reference),
          medianHttpMs: Number(times.sort((a, b) => a - b)[4].toFixed(2)),
        });
      },
      ["--history", String(size)],
    );
  }
}

// The authentication suite deliberately exhausts the login quota. Use a fresh process for the browser.
await withHost(checkAuth);
await withHost(async (base) => {
  const client = new AuthClient(base);
  await client.session();
  assert.equal((await client.login()).status, 200);
  const get = async (path) => {
    const response = await client.fetch(path);
    assert.equal(response.status, 200, path);
    return response.json();
  };
  const today = santiagoToday();
  const browser = await chromium.launch({
    headless: true,
    channel: process.env.PLAYWRIGHT_CHANNEL || "msedge",
  });
  try {
    const page = await browser.newPage({
      viewport: { width: 390, height: 844 },
      isMobile: true,
      hasTouch: true,
      timezoneId: "America/Santiago",
      reducedMotion: "reduce",
      serviceWorkers: "block",
    });
    page.setDefaultTimeout(8000);
    const errors = [],
      calls = [],
      images = [];
    page.on("pageerror", (error) => errors.push(error.message));
    page.on("response", (response) => {
      if (!response.ok() && response.status() >= 400)
        errors.push(response.status() + " " + new URL(response.url()).pathname);
    });
    await page.route("**/*", (route) => {
      const req = route.request(),
        url = new URL(req.url());
      if (url.origin !== base) {
        errors.push("unexpected origin");
        return route.abort();
      }
      if (url.pathname.startsWith("/api/"))
        calls.push(req.method() + " " + url.pathname);
      // The only stub. Database.GetDbConnection() is relational-only.
      if (url.pathname === "/api/database-info")
        return route.fulfill({
          json: {
            database: "integration",
            isDemo: true,
            hasLegacySeedHistory: false,
          },
        });
      return route.continue();
    });
    const button = (name) => page.getByRole("button", { name, exact: true });
    const link = (name) =>
      page.getByRole("link", { name, exact: true }).first();
    const capture = async (name) => {
      await page.evaluate(() => document.fonts.ready);
      assert.ok(
        await page.evaluate(
          () => document.documentElement.scrollWidth <= innerWidth,
        ),
        name + " overflow",
      );
      const file = page.viewportSize().width + "-" + name + ".png";
      await page.screenshot({ path: out + "/" + file });
      images.push(file);
    };
    const count = (path) => calls.filter((c) => c === path).length;
    await page.goto(base);
    const password = page.getByLabel("Contraseña", { exact: true });
    await password.fill(testPassword);
    await button("Entrar").click();
    await page.locator(".stats-grid").waitFor();
    await link("Importar").click();
    const editor = page.getByLabel("JSON de la actividad");
    const walk = {
      date: today,
      type: "Walking",
      durationSeconds: 911,
      walking: walkingExample,
    };
    await editor.fill(JSON.stringify({ ...walk, durationSeconds: -1 }));
    await button("Validar").click();
    await page.locator("#import-problems").waitFor();
    assert.equal(count("POST /api/activities"), 0);
    await capture("error");
    await editor.fill(
      JSON.stringify(walk).slice(0, -1) +
        ',"rawPayload":{"id":9007199254740993,"big":1e400}}',
    );
    await button("Validar").click();
    await page.getByLabel("Vista previa").waitFor();
    await button("Importar actividad").click();
    assert.equal((await get("/api/activities")).length, 0);
    await button("Confirmar y guardar").click();
    await page
      .getByRole("heading", { name: "Tu caminata en detalle" })
      .waitFor();
    assert.equal(count("POST /api/activities"), 1);
    const detail = await get("/api" + new URL(page.url()).pathname);
    assert.match(detail.rawPayloadJson, /9007199254740993/);
    assert.equal(detail.walking.steps, 1616);
    await capture("caminata");
    await link("Actividades").click();
    await page.locator("tr").filter({ hasText: "Caminata" }).first().waitFor();

    for (const activity of [
      {
        type: "Running",
        durationSeconds: 1800,
        running: {
          distanceKm: 5,
          averagePaceSecondsPerKm: 360,
          averageHeartRate: 145,
        },
      },
      {
        type: "Strength",
        durationSeconds: 900,
        exercises: [
          {
            exerciseName: "Press",
            order: 1,
            sets: [{ setNumber: 1, reps: 10, weightKg: 20 }],
          },
        ],
      },
    ]) {
      const response = await client.fetch("/api/activities", {
        method: "POST",
        body: JSON.stringify({ date: today, ...activity }),
      });
      assert.equal(response.status, 201);
    }
    await link("Cuerpo").click();
    await page.locator('[name="weightKg"]').fill("72.5");
    await button("Guardar medición").click();
    await page.locator(".chart-summary").filter({ hasText: "72,5" }).waitFor();
    assert.equal((await get("/api/body-measurements"))[0].weightKg, 72.5);
    await capture("cuerpo");
    await link("Progreso").click();
    await page.getByLabel("Ejercicio", { exact: true }).selectOption("Press");
    await page.getByRole("heading", { name: "Historial · Press" }).waitFor();
    assert.match(
      await page.locator(".progress-session").first().innerText(),
      /200/,
    );
    await capture("fuerza");
    await link("Resumen").click();
    await page.locator(".stats-grid").waitFor();
    assert.match(
      await page.locator(".stat-value").first().innerText(),
      /^3\s*sesiones/,
    );
    assert.equal(count("GET /api/analytics"), 0);
    await capture("resumen");
    const report = page.waitForResponse((r) =>
      r.url().startsWith(base + "/api/analytics?"),
    );
    await link("Ver evolución").click();
    const response = await report;
    assert.equal(response.status(), 200);
    const bytes = await response.body();
    const summary = JSON.parse(bytes);
    assert.equal(summary.totals.sessions, 3);
    assert.equal(summary.totals.km, 6.26);
    assert.equal(summary.strength.detailsRequested, false);
    assert.doesNotMatch(
      bytes.toString(),
      /rawPayload|9007199254740993|bodyFatPercentage|1e400/,
    );
    await page.locator(".ev-summary").waitFor();
    assert.equal(
      await page.locator(".ev-numbers strong").first().innerText(),
      "3",
    );
    await page.getByLabel("Métrica semanal").selectOption("Carga");
    for (const [width, height] of [
      [320, 568],
      [390, 844],
      [430, 932],
      [768, 1024],
      [1440, 900],
      [1920, 1080],
    ]) {
      await page.setViewportSize({ width, height });
      await page.evaluate(() => window.scrollTo(0, 0));
      await capture("evolucion");
    }
    assert.equal(count("GET /api/analytics"), 1);
    await page.getByLabel("Detalle de fuerza").check();
    assert.equal(count("GET /api/analytics"), 1);
    const updated = page.waitForResponse(
      (r) =>
        r.url().includes("/api/analytics?") &&
        r.url().includes("includeStrength=true"),
    );
    await button("Aplicar").click();
    const strength = (await (await updated).json()).strength;
    assert.equal(strength.detailsRequested, true);
    assert.equal(strength.exerciseCount, 1);
    assert.equal(strength.exercises[0].volumeKg, 200);
    await page
      .locator(".ev-journal > details > summary")
      .filter({ hasText: "Sesiones de fuerza" })
      .click();
    await page
      .getByRole("link", { name: /Historial completo de Press/ })
      .click();
    await page.getByRole("heading", { name: "Historial · Press" }).waitFor();
    assert.equal(count("GET /api/analytics"), 2);
    await button("Cerrar sesión").click();
    await password.waitFor();
    assert.equal(
      (await page.request.get(base + "/api/analytics")).status(),
      401,
    );
    assert.deepEqual(errors, []);
    await writeFile(
      out + "/index.html",
      '<!doctype html><meta charset="utf-8"><title>Trazo · Integración local</title><style>body{background:#111;color:white;font:16px system-ui}img{max-width:100%}</style>' +
        images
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
    console.log(
      "PASS login, import, walking, body, strength, dashboard, analytics, logout",
      bytes.length,
      "bytes",
      images.length,
      "screenshots",
    );
  } finally {
    await browser.close();
  }
});
