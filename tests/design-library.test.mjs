import { test } from "node:test";
import assert from "node:assert/strict";
import {
  createLayer,
  limits,
} from "../frontend/src/themes/procedural/design.ts";
import {
  readLibrary,
  saveEntry,
  removeEntry,
  duplicateEntry,
  libraryKey,
  exportDesign,
  importDesign,
} from "../frontend/src/themes/studio/library.ts";
import {
  savePreference,
  readPreference,
} from "../frontend/src/themes/preference.ts";

const item = {
  name: "Órbita lenta",
  design: {
    schemaVersion: 1,
    generatorVersion: 1,
    layers: [createLayer("rose"), createLayer("sine")],
  },
};
function storage(t) {
  const data = new Map();
  const previous = Object.getOwnPropertyDescriptor(globalThis, "localStorage");
  Object.defineProperty(globalThis, "localStorage", {
    configurable: true,
    value: {
      getItem: (k) => data.get(k) ?? null,
      setItem: (k, v) => data.set(k, v),
    },
  });
  globalThis.window = new EventTarget();
  t.after(() => {
    delete globalThis.window;
    if (previous) Object.defineProperty(globalThis, "localStorage", previous);
    else delete globalThis.localStorage;
  });
  return data;
}

test("named compound designs survive storage, duplication, editing and independent palette changes", (t) => {
  storage(t);
  const first = saveEntry(item);
  const copy = duplicateEntry(first);
  assert.notEqual(copy.id, first.id);
  const updated = saveEntry({ ...item, name: "Otro nombre" }, first);
  assert.deepEqual(readLibrary(), [copy, updated]);
  assert.throws(() => removeEntry(first), /pestaña/);
  assert.throws(() => saveEntry(item, first), /pestaña/);
  removeEntry(copy);
  assert.deepEqual(readLibrary(), [updated]);
  const preference = {
    version: 2,
    palette: "alba",
    background: { kind: "custom", id: updated.id },
    paused: false,
  };
  assert.ok(savePreference(preference));
  assert.deepEqual(readPreference(), preference);
  assert.equal(readLibrary().length, 1);
});

test("JSON reproduces the design without local IDs and rejects malformed or unsafe input", () => {
  const exported = exportDesign({ ...item, id: "private", palette: "pulso" });
  assert.deepEqual(JSON.parse(exported), item);
  assert.deepEqual(importDesign(exported), item);
  assert.deepEqual(
    importDesign(JSON.stringify(item.design)).design,
    item.design,
  );
  for (const bad of [
    "<svg/>",
    "{",
    null,
    { ...item, name: "<b>" },
    { ...item, name: " " },
    { ...item, name: "x".repeat(61) },
    { ...item, html: "test" },
    { ...item, design: { ...item.design, generatorVersion: 2 } },
  ]) {
    assert.throws(() => importDesign(JSON.stringify(bad)));
  }
  assert.throws(() => importDesign(" ".repeat(limits.bytes) + exported));
});

test("library protects corrupt data, full storage and quota failures", (t) => {
  const data = storage(t);
  data.set(libraryKey, "broken");
  assert.throws(() => saveEntry(item));
  assert.equal(data.get(libraryKey), "broken");
  data.clear();
  for (let i = 0; i < 50; i++) saveEntry(item);
  assert.throws(() => saveEntry(item), /50/);
  const saved = readLibrary();
  localStorage.setItem = () => {
    throw Error("blocked");
  };
  assert.throws(() => removeEntry(saved[0]), /guardar/);
  assert.deepEqual(readLibrary(), saved);
});
