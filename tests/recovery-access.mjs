// Private rehearsal. Never log URLs, browser content, exceptions or credentials.
import { pathToFileURL } from "node:url";

let stage = 11;
let browser;
function check(value) {
  if (!value) throw new Error();
}
try {
  let input = "";
  for await (const chunk of process.stdin) input += chunk;
  const { url, password, real } = JSON.parse(input);
  check(/^http:\/\/127\.0\.0\.1:\d+$/.test(url));
  const { chromium } = await import(
    process.env.PLAYWRIGHT_MODULE
      ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
      : "playwright"
  );
  browser = await chromium.launch({
    channel: "msedge",
    headless: true,
    args: [
      "--disable-background-networking",
      "--disable-sync",
      "--no-proxy-server",
      "--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE 127.0.0.1",
    ],
  });
  const context = await browser.newContext({
    viewport: { width: 390, height: 844 },
    timezoneId: "America/Santiago",
    reducedMotion: "reduce",
    serviceWorkers: "block",
    acceptDownloads: false,
  });
  let failed = false;
  await context.route("**/*", (route) => {
    const req = route.request();
    const dest = new URL(req.url());
    if (
      dest.origin === url &&
      (req.method() === "GET" ||
        (req.method() === "POST" &&
          ["/api/auth/login", "/api/auth/logout"].includes(dest.pathname)))
    )
      return route.continue();
    failed = true;
    return route.abort();
  });
  const page = await context.newPage();
  page.setDefaultTimeout(20000);
  page.on("pageerror", () => {
    failed = true;
  });
  page.on("response", (r) => {
    if (r.status() >= 400) failed = true;
  });
  const notice = async () => {
    const text = await page.locator("#recovery-notice").innerText();
    check(
      text.includes("Solo lectura") &&
        text.includes(real ? "Copia privada" : "Datos sintéticos"),
    );
    check(
      !failed &&
        (await page.evaluate(() =>
          Boolean(
            document
              .elementFromPoint(innerWidth / 2, 10)
              ?.closest("#recovery-notice"),
          ),
        )),
    );
    check(
      (await page
        .locator(
          '.delete-area:visible, .body-layout form:visible, a[href="/import"]:visible, a[href="/activities/new"]:visible',
        )
        .count()) === 0,
    );
  };
  const field = page.getByLabel("Contraseña", { exact: true });
  const response = (prefix) =>
    page.waitForResponse(
      (r) => r.url().startsWith(url + "/api/" + prefix) && r.ok(),
    );
  const duration = async (r) => {
    check((await r.finished()) === null);
    const ms = r.request().timing().responseEnd;
    check(ms >= 0);
    return Math.round(ms);
  };
  stage = 12;
  await page.goto(url);
  await field.fill(password);
  await notice();
  const login = response("auth/login");
  const dashboard = response("dashboard?");
  await page.getByRole("button", { name: "Entrar" }).click();
  console.log("login", await duration(await login));
  const firstQuery = await duration(await dashboard);
  await page.locator(".stats-grid").waitFor();
  console.log("dashboard", firstQuery);

  stage = 13;
  // Compare every detail with its listing without transferring the records to the runner.
  const detail = await page.evaluate(
    async (count) => {
      const get = async (path) => {
        const r = await fetch("/api/" + path);
        if (!r.ok || r.headers.get("cache-control") !== "no-store")
          throw new Error();
        return r.json();
      };
      const list = await get("activities");
      if (
        list.length !== count ||
        new Set(list.map((a) => a.id)).size !== count ||
        (await get("body-measurements")).length !== 1
      )
        return null;
      for (const item of list) {
        if (!/^[a-f0-9-]{36}$/i.test(item.id)) return null;
        const full = await get("activities/" + item.id);
        if (
          item.id !== full.id ||
          item.date !== full.date ||
          item.type !== full.type
        )
          return null;
      }
      const day = list[0].date;
      const report = await get("analytics?from=" + day + "&to=" + day);
      return report.totals.sessions ===
        list.filter((a) => a.date === day).length
        ? list[0].id
        : null;
    },
    real ? 31 : 3,
  );
  check(detail);

  for (const [width, height] of [
    [390, 844],
    [1440, 900],
  ]) {
    await page.setViewportSize({ width, height });
    stage = 14;
    await page.goto(url + "/activities/" + detail);
    await page.locator(".subjective").waitFor();
    await notice();
    stage = 15;
    await page.goto(url + "/body");
    await page.locator(".body-layout .chart-summary").waitFor();
    await notice();
    stage = 16;
    await page.goto(url + "/progress/evolution");
    await page.locator(".ev-summary").waitFor();
    await notice();
    stage = 17;
    await page.getByRole("button", { name: "24 semanas" }).click();
    await page.getByLabel("Detalle de fuerza").check();
    const applied = response("analytics?");
    await page.getByRole("button", { name: "Aplicar", exact: true }).click();
    const res = await applied;
    check(new URL(res.url()).searchParams.get("includeStrength") === "true");
    const report = await res.json();
    check(report.totals.sessions > 0);
    await page
      .locator(".ev-numbers strong")
      .first()
      .filter({ hasText: new RegExp("^" + report.totals.sessions + "$") })
      .waitFor();
    await notice();
  }
  stage = 18;
  await page.locator(".logout-button").click();
  await field.waitFor();
  await notice();
  check(
    (
      await context.request.get(url + "/api/activities", { maxRedirects: 0 })
    ).status() === 401,
  );
  await context.close();
  await browser.close();
  console.log("PASS");
} catch {
  process.exitCode = stage;
  await browser?.close().catch(() => {});
}
