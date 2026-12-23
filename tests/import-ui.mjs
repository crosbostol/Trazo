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
const out = fileURLToPath(
  new URL("../artifacts/import-phase2/", import.meta.url),
);
const dist = fileURLToPath(new URL("../frontend/dist/", import.meta.url));
const invalid = JSON.stringify(
  {
    date: "2026-02-30",
    type: "Running",
    durationSeconds: 900,
    notes: "Muestra ñ😀",
    rawPayload: { private: "NEVER_COPY" },
    running: { laps: [{ lapNumber: 1, durationSeconds: 417.6 }] },
  },
  null,
  2,
);
const valid = invalid
  .replace("02-30", "02-28")
  .replace("417.6", "418")
  .replace('"NEVER_COPY"', "9007199254740993");
try {
  await mkdir(out, { recursive: true });
  for (const width of [390, 320, 1440]) {
    const context = await browser.newContext({
      viewport: { width, height: width === 320 ? 700 : 900 },
      hasTouch: width < 500,
      isMobile: width < 500,
    });
    await context.grantPermissions(["clipboard-read", "clipboard-write"], {
      origin,
    });
    const page = await context.newPage();
    page.setDefaultTimeout(5000);
    const exceptions = [];
    page.on("pageerror", (e) => exceptions.push(e.message));
    let logged = true,
      status = 400,
      posts = 0,
      lastBody,
      sessions = 0;
    const issues = [
      {
        path: "running.laps[0].durationSeconds",
        message: "Usa segundos enteros positivos.",
        code: "integer_required",
      },
      {
        path: "durationSeconds",
        message: "La duración no coincide con el total.",
        code: "duration_mismatch",
        relatedPaths: ["running.totalDurationSeconds"],
      },
    ];
    await context.route("**/*", async (route) => {
      const url = new URL(route.request().url());
      if (url.origin !== origin) return route.abort();
      const p = url.pathname;
      if (p.startsWith("/assets/") && /^\/assets\/[\w.-]+$/.test(p))
        return route.fulfill({ path: path.join(dist, p) });
      if (p === "/ai-import.txt")
        return route.fulfill({
          path: path.join(dist, "ai-import.txt"),
          contentType: "text/plain; charset=utf-8",
        });
      if (!p.startsWith("/api/"))
        return route.fulfill({ path: path.join(dist, "index.html") });
      const json = (value, status = 200) =>
        route.fulfill({ json: value, status });
      if (p === "/api/auth/session") {
        sessions++;
        return json({ authenticated: logged, csrfToken: "test" });
      }
      if (p === "/api/auth/login") {
        logged = true;
        return json({ authenticated: true, csrfToken: "new" });
      }
      if (p === "/api/auth/logout") {
        logged = false;
        return route.fulfill({ status: 204 });
      }
      if (p === "/api/database-info")
        return json({ database: "Prueba local", isDemo: true });
      if (p === "/api/activities" && route.request().method() === "POST") {
        posts++;
        lastBody = route.request().postData();
        if (status === 401) logged = false;
        if (status === 0) return route.abort();
        if (status === "csrf") return json({ code: "csrf_invalid" }, 400);
        if (status === 201) return json({ id: "created" }, 201);
        return json(
          status === 400
            ? { issues, errors: { durationSeconds: ["Error"] } }
            : {
                title: "PRIVATE",
                code: status === 500 ? "storage_failure" : null,
              },
          status,
        );
      }
      return json({}, 404);
    });
    const editor = page.locator("#activity-json");
    const button = (name) => page.getByRole("button", { name, exact: true });
    const click = (name) => button(name).click();
    const submit = async () => {
      await click("Importar actividad");
      await button("Confirmar y guardar").evaluate((el) => {
        el.click();
        el.click();
      });
    };
    await page.goto(origin + "/import");
    await editor.fill(invalid);
    const guide = page.locator(".import-guide");
    const toggle = guide.locator("summary");
    await toggle.click();
    const guideUrl = origin + "/ai-import.txt";
    const link = guide.getByRole("link", { name: "Abrir guía" });
    assert.equal(await link.getAttribute("href"), guideUrl);
    assert.equal(await link.getAttribute("target"), "_blank");
    const [tab] = await Promise.all([
      context.waitForEvent("page"),
      link.click(),
    ]);
    await tab.waitForLoadState();
    assert.equal(tab.url(), guideUrl);
    assert.match(
      await tab.locator("body").innerText(),
      /Guía para generar una actividad JSON/,
    );
    await tab.close();
    await page.bringToFront();
    await click("Copiar enlace");
    await guide.getByText("Enlace copiado.").waitFor();
    assert.equal(
      await page.evaluate(() => navigator.clipboard.readText()),
      guideUrl,
    );
    await click("Copiar instrucciones");
    await guide.getByText(/Instrucciones copiadas/).waitFor();
    const prompt = await page.evaluate(() => navigator.clipboard.readText());
    assert.ok(
      prompt.includes(guideUrl) && prompt.includes("datos obligatorios"),
    );
    assert.doesNotMatch(prompt, /NEVER_COPY|417\.6|Muestra/);
    assert.equal(await editor.inputValue(), invalid);
    assert.ok(
      await page.evaluate(
        () => document.documentElement.scrollWidth <= innerWidth,
      ),
    );
    await editor.fill("");
    await guide.evaluate((el) => el.scrollIntoView({ block: "center" }));
    await page.screenshot({ path: path.join(out, "guide-" + width + ".png") });
    await toggle.click();
    await editor.fill(invalid);
    await click("Validar");
    const panel = page.locator("#import-problems");
    await panel.waitFor();
    assert.equal(await panel.locator("li").count(), 2);
    assert.equal(await editor.inputValue(), invalid);
    assert.equal(posts, 0);
    assert.ok(
      await page.evaluate(
        () => document.documentElement.scrollWidth <= innerWidth,
      ),
    );
    await panel.evaluate((el) => el.scrollIntoView({ block: "center" }));
    await page.screenshot({ path: path.join(out, "errors-" + width + ".png") });
    await click("Copiar errores para ChatGPT");
    await page.getByText(/Errores copiados/).waitFor();
    const text = await page.evaluate(() => navigator.clipboard.readText());
    assert.match(text, /laps\[0\].durationSeconds/);
    assert.doesNotMatch(text, /417.6|NEVER_COPY|notes|rawPayload/);
    await panel.locator("li button").last().click();
    assert.equal(
      await editor.evaluate((el) => el.selectionStart),
      invalid.indexOf("417.6"),
    );
    await editor.fill(valid);
    await click("Validar");
    await page.getByLabel("Vista previa").waitFor();
    assert.equal(posts, 0);
    await submit();
    await panel.waitFor();
    assert.equal(await panel.locator("li").count(), 2);
    assert.equal(posts, 1);
    assert.equal(lastBody, valid);
    assert.equal(await editor.inputValue(), valid);
    if (width === 390) {
      await page.evaluate(() =>
        Object.defineProperty(navigator, "clipboard", {
          value: { writeText: () => Promise.reject(new Error()) },
        }),
      );
      await toggle.click();
      await click("Copiar instrucciones");
      assert.equal(
        await guide.getByLabel("Texto para copiar").inputValue(),
        prompt.replaceAll("\r\n", "\n"),
      );
      await click("Copiar enlace");
      assert.equal(
        await guide.getByLabel("Texto para copiar").inputValue(),
        guideUrl,
      );
      await toggle.click();
      await click("Copiar errores para ChatGPT");
      await panel.getByText(/permisos del portapapeles/).waitFor();
      for (const [next, phrase] of [
        [403, "permiso"],
        [413, "tamaño"],
        [429, "intentos"],
        [500, "almacenamiento"],
        [503, "temporalmente"],
        [0, "evitar duplicados"],
        ["csrf", "formulario"],
      ]) {
        const before = posts;
        status = next;
        await submit();
        await panel.getByText(new RegExp(phrase)).waitFor();
        assert.equal(posts, before + 1);
        assert.equal(await editor.inputValue(), valid);
        assert.doesNotMatch(await panel.innerText(), /PRIVATE/);
      }
      await page.waitForLoadState("networkidle");
      assert.ok(sessions >= 2);
      status = 401;
      await submit();
      const login = async () => {
        await page.locator("#login-password").fill("synthetic");
        await click("Entrar");
        await editor.waitFor();
      };
      await login();
      assert.equal(await editor.inputValue(), valid);
      assert.equal(await button("Confirmar y guardar").count(), 0);
      assert.ok(
        await page.evaluate(
          () => localStorage.length === 0 && sessionStorage.length === 0,
        ),
      );
      await click("Cerrar sesión");
      await login();
      assert.equal(await editor.inputValue(), "");
      await editor.fill(valid);
      await click("Validar");
      status = 201;
      await submit();
      await page.waitForURL("**/activities/created");
      await page.getByRole("link", { name: "Importar", exact: true }).click();
      assert.equal(await editor.inputValue(), "");
    }
    assert.deepEqual(exceptions, []);
    await context.close();
    console.log("PASS import UI at", width);
  }
} finally {
  await browser.close();
}
