// Build a test-only entry point. Render the real App with a supplied design,
// without exposing test controls or an editor in the shipped application.
import assert from "node:assert/strict";
import { mkdir } from "node:fs/promises";
import { fileURLToPath, pathToFileURL } from "node:url";
import path from "node:path";
import { createRequire } from "node:module";
import { presets } from "../frontend/src/themes/preference.ts";
import { dashboardPage, origin } from "./theme-browser.mjs";
import {
  generators,
  initialParameters,
} from "../frontend/src/themes/procedural/catalog.ts";
import {
  createLayer,
  inspectDesign,
} from "../frontend/src/themes/procedural/design.ts";

const root = fileURLToPath(new URL("../frontend/", import.meta.url));
const requireFromFrontend = createRequire(path.join(root, "package.json"));
const { build, normalizePath } = await import(
  pathToFileURL(requireFromFrontend.resolve("vite")).href
);
const out = fileURLToPath(new URL("../artifacts/themes-3b/", import.meta.url));
const dist = path.join(out, "build");
await mkdir(out, { recursive: true });
await build({
  root,
  logLevel: "error",
  build: { outDir: dist, emptyOutDir: false, copyPublicDir: false },
  plugins: [
    {
      name: "test-procedural-backgrounds",
      enforce: "pre",
      load(id) {
        if (
          normalizePath(id) !== normalizePath(path.join(root, "src/main.tsx"))
        )
          return;
        return `
        import {createRoot} from "react-dom/client";
        import {flushSync} from "react-dom";
        import "./index.css";
        import App from "./App.tsx";
        import {DesignContext} from "./themes/themeContext";
        const app=<App/>;
        const root=createRoot(document.getElementById("root"));
        window.renderDesign=design=>flushSync(()=>root.render(<DesignContext.Provider value={design}>{app}</DesignContext.Provider>));
        window.renderDesign();
      `;
      },
    },
  ],
});
const { chromium } = await import(
  process.env.PLAYWRIGHT_MODULE
    ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
    : "playwright"
);
const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL || "msedge",
  headless: true,
});

const design = (...layers) => ({
  schemaVersion: 1,
  generatorVersion: 1,
  layers,
});
const overlay = design(
  { ...createLayer("archimedean"), opacity: 0.2, lines: 5 },
  {
    ...createLayer("rose"),
    opacity: 0.18,
    scale: 0.68,
    motion: { kind: "rotate", direction: -1, seconds: 42 },
  },
);
const modulated = design({
  ...createLayer("logarithmic"),
  lines: 7,
  modulation: {
    family: "sine",
    parameters: { ...initialParameters("sine"), frequency: 8, amplitude: 0.8 },
    influence: 0.86,
  },
});
const stress = design(
  ...["gielis", "lissajous"].map((id) => ({
    ...createLayer(id),
    lines: 12,
    opacity: 0.3,
    strokeWidth: 3,
  })),
);

// Composite the brightest glow and a fully covered intersection, even if
// neither currently falls beneath a label in this viewport.
function worstContrast(svg) {
  const styles = getComputedStyle(svg);
  const ctx = document
    .createElement("canvas")
    .getContext("2d", { willReadFrequently: true });
  function paint(name, alpha = 1) {
    ctx.globalAlpha = alpha;
    ctx.fillStyle = styles.getPropertyValue(name);
    ctx.fillRect(0, 0, 1, 1);
  }
  function luminance() {
    const components = Array.from(ctx.getImageData(0, 0, 1, 1).data)
      .slice(0, 3)
      .map((channel) => {
        const v = channel / 255;
        return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
      });
    return (
      components[0] * 0.2126 + components[1] * 0.7152 + components[2] * 0.0722
    );
  }
  paint("--background");
  paint("--glow");
  paint("--light", Number(getComputedStyle(svg.firstElementChild).opacity));
  const brightest = luminance();
  paint("--text-muted");
  return (luminance() + 0.05) / (brightest + 0.05);
}

try {
  for (const width of [390, 320, 1440]) {
    const { context, page, requests, errors } = await dashboardPage(
      browser,
      width,
      dist,
    );
    const render = (design) =>
      page.evaluate((value) => window.renderDesign(value), design);
    const pattern = page.locator(".procedural-pattern");
    const screenshot = (name) =>
      page.screenshot({ path: path.join(out, name + "-" + width + ".png") });
    const active = () =>
      page
        .locator(".curve-motion")
        .evaluateAll((nodes) =>
          nodes.map((n) => getComputedStyle(n).animationPlayState),
        );
    await page.goto(origin);
    await page.locator(".recharts-line-curve").waitFor({ state: "attached" });
    await page.evaluate(() => document.fonts.ready);
    assert.ok(!requests.some((p) => p.includes("ProceduralBackdrop")));
    await render(overlay);
    await pattern.waitFor();
    await page.waitForTimeout(600);
    const baseline = requests.length;
    for (const { id } of generators) {
      const layer = createLayer(id);
      await render(design(layer));
      assert.equal(await page.locator(".rhythm-backdrop").count(), 1);
      assert.equal(await pattern.locator("use").count(), layer.lines);
      assert.ok(
        await pattern.evaluate((svg) =>
          [...svg.querySelectorAll("use")].every((use) => {
            const box = use.getBBox();
            return (
              box.width > 0 &&
              box.height > 0 &&
              use.getAttribute("href").startsWith("#")
            );
          }),
        ),
      );
      await screenshot(id);
    }
    await render(modulated);
    await screenshot("modulated");
    await render(overlay);
    assert.deepEqual(await active(), ["running", "running"]);
    assert.deepEqual(
      await pattern
        .locator(".curve-motion")
        .evaluateAll((nodes) =>
          nodes.map((n) => getComputedStyle(n).animationDirection),
        ),
      ["normal", "reverse"],
    );
    await screenshot("overlay");
    await page.evaluate(() => {
      Object.defineProperty(document, "hidden", {
        value: true,
        configurable: true,
      });
      document.dispatchEvent(new Event("visibilitychange"));
    });
    await page.waitForFunction(
      () => document.documentElement.dataset.motion === "off",
    );
    assert.deepEqual(await active(), ["paused", "paused"]);
    await page.evaluate(() => {
      delete document.hidden;
      document.dispatchEvent(new Event("visibilitychange"));
    });
    await page.waitForFunction(
      () => document.documentElement.dataset.motion === "on",
    );
    await page.emulateMedia({ reducedMotion: "reduce" });
    await page.waitForFunction(
      () => document.documentElement.dataset.motion === "off",
    );
    assert.equal(
      await pattern.evaluate(
        (svg) => svg.getAnimations({ subtree: true }).length,
      ),
      0,
    );
    await render(design({ ...createLayer("rose"), opacity: 0.3 }));
    await page.getByRole("button", { name: "Apariencia" }).click();
    let minContrast = Infinity;
    for (const { id } of presets) {
      await page.locator(".theme-options label[data-theme=" + id + "]").click();
      const ratio = await pattern.evaluate(worstContrast);
      assert.ok(ratio >= 4.5, id + " " + ratio);
      minContrast = Math.min(minContrast, ratio);
    }
    await page.getByText("Cancelar", { exact: true }).click();
    await render(stress);
    assert.equal(await pattern.locator("use").count(), 24);
    const ceiling = await pattern
      .locator(":scope > g")
      .evaluate((g) => Number(getComputedStyle(g).opacity));
    assert.ok(ceiling > 0 && ceiling <= 0.21);
    await screenshot("stress");
    const times = await page.evaluate((value) => {
      const samples = [];
      for (let i = 0; i < 55; i++) {
        const layer = value.layers[0];
        const next = {
          ...value,
          layers: [
            {
              ...layer,
              parameters: { ...layer.parameters, exponent: 1 + (i % 50) / 10 },
            },
            value.layers[1],
          ],
        };
        const start = performance.now();
        window.renderDesign(next);
        document.querySelector(".procedural-pattern").getBoundingClientRect();
        if (i >= 5) samples.push(performance.now() - start);
      }
      return samples.sort((a, b) => a - b);
    }, stress);
    console.log({
      width,
      points: inspectDesign(stress).budget.points,
      minContrast,
      medianMs: times[24],
      p95Ms: times[47],
    });
    await page.emulateMedia({ reducedMotion: "no-preference" });
    await page.waitForFunction(
      () => document.documentElement.dataset.motion === "on",
    );
    await page.getByRole("button", { name: "Apariencia" }).click();
    await page.getByRole("switch").click();
    assert.deepEqual(await active(), ["paused", "paused"]);
    await page.getByText("Cancelar", { exact: true }).click();
    assert.deepEqual(await active(), ["running", "running"]);
    await render(design({ ...createLayer("rose"), lines: 1000 }));
    assert.equal(await pattern.count(), 0);
    await page.locator(".page-title").waitFor();
    await render(undefined);
    await page.locator(".rhythm-lanes").waitFor();
    assert.equal(await page.locator(".curve-motion").count(), 0);
    assert.deepEqual(requests.slice(baseline), []);
    assert.deepEqual(errors, []);
    await context.close();
  }
} finally {
  await browser.close();
}
