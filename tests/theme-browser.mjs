import path from "node:path";
export const origin = "http://127.0.0.1:4173";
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

export async function dashboardPage(browser, width, dist) {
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

  return { page, context, requests, errors };
}
