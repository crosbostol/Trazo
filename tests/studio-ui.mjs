import assert from "node:assert/strict";
import { mkdir, readFile } from "node:fs/promises";
import { fileURLToPath, pathToFileURL } from "node:url";
import path from "node:path";
import { dashboardPage, origin } from "./theme-browser.mjs";
import { generators } from "../frontend/src/themes/procedural/catalog.ts";
import {
  libraryKey,
  importDesign,
} from "../frontend/src/themes/studio/library.ts";

const { chromium } = await import(
  process.env.PLAYWRIGHT_MODULE
    ? pathToFileURL(process.env.PLAYWRIGHT_MODULE).href
    : "playwright"
);
const browser = await chromium.launch({
  channel: process.env.PLAYWRIGHT_CHANNEL || "msedge",
  headless: true,
});
const dist = fileURLToPath(new URL("../frontend/dist/", import.meta.url));
const out = fileURLToPath(new URL("../artifacts/themes-3c/", import.meta.url));
await mkdir(out, { recursive: true });

try {
  for (const width of [390, 320, 1440]) {
    const { page, context, requests, errors } = await dashboardPage(
      browser,
      width,
      dist,
    );
    page.on("pageerror", (err) => console.error(err.message));
    const dialog = page.getByRole("dialog");
    const button = (name) => page.getByRole("button", { name, exact: true });
    const click = (name) => button(name).click();
    const field = (name) => dialog.getByLabel(name, { exact: true });
    const name = field("Nombre del diseño");
    const storage = () =>
      page.evaluate(
        (k) => JSON.parse(localStorage.getItem(k) ?? "[]"),
        libraryKey,
      );
    const settle = () =>
      page.evaluate(
        () =>
          new Promise((resolve) =>
            requestAnimationFrame(() => requestAnimationFrame(() => resolve())),
          ),
      );
    const capture = async (key) => {
      await settle();
      assert.ok(
        await dialog.evaluate(
          (el) =>
            el.scrollWidth <= el.clientWidth &&
            document.documentElement.scrollWidth <= innerWidth,
        ),
        key,
      );
      await page.screenshot({
        path: path.join(out, key + "-" + width + ".png"),
      });
    };
    async function enter() {
      await click("Apariencia");
      await click("Crea tu Trazo");
      await button("Biblioteca").waitFor();
    }
    await page.goto(origin);
    await page.locator(".recharts-line-curve").waitFor({ state: "attached" });
    assert.ok(!requests.some((url) => url.includes("Studio-")));
    await enter();
    await page.evaluate(() => document.fonts.ready);
    await capture("simple");
    await click("Pausar animación");
    assert.ok(
      await dialog
        .locator(".curve-motion")
        .evaluate((n) => getComputedStyle(n).animationPlayState === "paused"),
    );
    await click("Reanudar animación");
    assert.equal(
      await dialog.locator(".design-canvas svg.procedural-pattern").count(),
      1,
    );
    const baseline = requests.length;
    for (const { id } of generators) {
      await field("Familia").selectOption(id);
      await settle();
      assert.ok((await dialog.locator(".design-canvas use").count()) > 0);
    }
    await click("Espiral");
    await click("Fijar Familia");
    await dialog.locator('.palette-options label[data-theme="orbita"]').click();
    await click("Fijar paleta");
    const pathBefore = await dialog.locator("defs path").getAttribute("d");
    await click("Sorpréndeme");
    assert.equal(await field("Familia").inputValue(), "logarithmic");
    assert.equal(
      await dialog.locator(".studio").getAttribute("data-theme"),
      "orbita",
    );
    await click("Deshacer último cambio aleatorio");
    await settle();
    assert.equal(
      await dialog.locator("defs path").getAttribute("d"),
      pathBefore,
    );
    await click("Avanzado");
    await dialog.locator(".composition select").selectOption("modulate");
    await field("Influencia").press("Home");
    await settle();
    assert.equal(
      await dialog.locator("defs path").getAttribute("d"),
      pathBefore,
    );
    await field("Influencia").press("End");
    await settle();
    assert.notEqual(
      await dialog.locator("defs path").getAttribute("d"),
      pathBefore,
    );
    await click("Fijar geometría principal");
    await dialog.locator(".composition select").selectOption("overlay");
    await click("Capa 2");
    await field("Familia").selectOption("lissajous");
    await dialog
      .locator(".studio-controls")
      .evaluate((el) => (el.scrollTop = 0));
    await capture("advanced");
    await click("Pantalla completa");
    await click("Ocultar controles");
    assert.equal(await dialog.locator(".stage-actions").count(), 0);
    await capture("full");
    await click("Mostrar controles");
    await click("Ver en el diario");
    await page.locator(".rhythm-backdrop .procedural-pattern").waitFor();
    await page.waitForTimeout(520);
    await click("Ocultar controles");
    assert.equal(
      await page.locator("html").getAttribute("data-theme"),
      "orbita",
    );
    await capture("diary");
    await page.keyboard.press("Escape");
    assert.equal(await button("Capa 2").getAttribute("aria-pressed"), "true");
    await click("Pantalla completa");
    await click("Volver al editor");
    assert.equal(
      await page.locator("html").getAttribute("data-theme"),
      "ritmo",
    );
    assert.deepEqual(await storage(), []);
    await name.fill("Doble curva");
    await click("Guardar");
    await capture("saved");
    assert.equal((await storage())[0].design.layers.length, 2);
    await click("Biblioteca");
    await click("Duplicar Doble curva");
    await capture("library");
    const [copy, original] = await storage();
    assert.notEqual(copy.id, original.id);
    await click("Eliminar " + copy.name);
    await click("Cancelar");
    assert.equal((await storage()).length, 2);
    await click("Eliminar " + copy.name);
    await click("Confirmar eliminación");
    const downloading = page.waitForEvent("download");
    await click("Exportar Doble curva");
    const download = await downloading;
    const json = await readFile(await download.path(), "utf8");
    assert.deepEqual(importDesign(json).design, original.design);
    assert.ok(!json.includes(original.id));
    const upload = (buffer) =>
      dialog.locator("input[type=file]").setInputFiles({
        name: "trazo.json",
        mimeType: "application/json",
        buffer: Buffer.from(buffer),
      });
    await upload(" ".repeat(32769));
    await dialog.getByText("El archivo supera 32 KiB.").waitFor();
    await upload("broken");
    await dialog.getByText("El archivo debe contener JSON válido.").waitFor();
    await upload(json);
    await name.fill("Importado");
    await click("Guardar");
    assert.equal((await storage()).length, 2);
    await click("Biblioteca");
    await click("Editar Importado");
    await name.fill("Editado");
    await click("Guardar y aplicar");
    await dialog.waitFor({ state: "hidden" });
    assert.equal((await storage())[0].name, "Editado");
    assert.deepEqual(
      requests.slice(baseline).filter((p) => p.startsWith("/api/")),
      [],
    );
    await page.reload();
    await page.locator(".rhythm-backdrop .procedural-pattern").waitFor();
    assert.equal(await page.locator(".curve-motion").count(), 2);
    assert.equal(
      await page.locator("html").getAttribute("data-theme"),
      "orbita",
    );
    await click("Apariencia");
    await dialog.locator('.palette-options label[data-theme="marea"]').click();
    await click("Aplicar");
    assert.equal(await page.locator(".curve-motion").count(), 2);
    assert.equal(
      await page.locator("html").getAttribute("data-theme"),
      "marea",
    );
    await enter();
    await click("Biblioteca");
    await click("Eliminar Editado");
    await click("Confirmar eliminación");
    await page.locator(".rhythm-backdrop .tide").waitFor({ state: "attached" });
    await click("Aplicar");
    await dialog.waitFor({ state: "hidden" });
    await page.locator(".rhythm-backdrop .procedural-pattern").waitFor();
    await enter();
    await click("Restaurar valores de la familia");
    await click("Volver a Apariencia");
    await click("Cancelar");
    assert.equal((await storage()).length, 1);
    await page.emulateMedia({ reducedMotion: "reduce" });
    await enter();
    assert.ok(await button("Movimiento reducido").isDisabled());
    assert.equal(
      await dialog.evaluate((el) => el.getAnimations({ subtree: true }).length),
      0,
    );
    if (width === 390) {
      await page.setViewportSize({ width: 844, height: 390 });
      await capture("landscape");
      await page.setViewportSize({ width: 390, height: 844 });
    }
    await name.fill("Sin espacio");
    await page.evaluate(() => {
      Storage.prototype.setItem = () => {
        throw new Error("Quota");
      };
    });
    await click("Guardar");
    await dialog.getByText(/No se pudo guardar/).waitFor();
    assert.equal((await storage()).length, 1);
    await page.keyboard.press("Escape");
    await button("Crea tu Trazo").waitFor();
    await page.keyboard.press("Escape");
    assert.deepEqual(errors, []);
    console.log("PASS studio", width);
    await context.close();
  }
} finally {
  await browser.close();
}
