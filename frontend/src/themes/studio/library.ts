import { designIdPattern } from "../preference.ts";
import {
  inspectDesign,
  limits,
  parseDesign,
  type Design,
} from "../procedural/design.ts";

export const libraryKey = "trazo.designs.v1";
export const maxEntries = 50;
export const maxName = 60;
export type Entry = { id: string; name: string; design: Design };
export type NamedDesign = Omit<Entry, "id">;

export function designName(input: unknown) {
  if (
    typeof input !== "string" ||
    !input.trim() ||
    input.trim().length > maxName ||
    /[<>]/u.test(input) ||
    Array.from(input).some((c) => c.charCodeAt(0) < 32)
  )
    throw new Error("Usa un nombre de 1 a 60 caracteres sin etiquetas.");
  return input.trim();
}

export function exportDesign({ name, design }: NamedDesign) {
  return JSON.stringify(
    { name: designName(name), design: inspectDesign(design).design },
    null,
    2,
  );
}

export function importDesign(text: string): NamedDesign {
  if (
    text.length > limits.bytes ||
    new TextEncoder().encode(text).length > limits.bytes
  )
    throw new Error("El archivo supera 32 KiB.");
  let value;
  try {
    value = JSON.parse(text);
  } catch {
    throw new Error("El archivo debe contener JSON válido.");
  }
  if (
    value &&
    typeof value === "object" &&
    Object.hasOwn(value, "name") &&
    Object.hasOwn(value, "design") &&
    Object.keys(value).length === 2
  )
    return {
      name: designName(value.name),
      design: inspectDesign(value.design).design,
    };
  return { name: "Diseño importado", design: parseDesign(text) };
}

export function readLibrary(): Entry[] {
  try {
    const raw = localStorage.getItem(libraryKey);
    if (raw === null) return [];
    if (raw.length > limits.bytes * maxEntries) throw new Error();
    const list = JSON.parse(raw);
    if (!Array.isArray(list) || list.length > maxEntries) throw new Error();
    const seen = new Set<string>();
    return list.map((item) => {
      if (
        !item ||
        typeof item.id !== "string" ||
        !designIdPattern.test(item.id) ||
        seen.has(item.id) ||
        Object.keys(item).length !== 3
      )
        throw new Error();
      seen.add(item.id);
      return {
        id: item.id,
        name: designName(item.name),
        design: inspectDesign(item.design).design,
      };
    });
  } catch {
    throw new Error(
      "No se pudo leer la biblioteca local. Comprueba el almacenamiento del navegador.",
    );
  }
}

export function subscribeLibrary(listener: () => void) {
  window.addEventListener("storage", listener);
  window.addEventListener(libraryKey, listener);
  return () => {
    window.removeEventListener("storage", listener);
    window.removeEventListener(libraryKey, listener);
  };
}

function persist(list: Entry[]) {
  try {
    localStorage.setItem(libraryKey, JSON.stringify(list));
  } catch {
    throw new Error(
      "No se pudo guardar. Revisa el espacio y los permisos del navegador.",
    );
  }
  window.dispatchEvent(new Event(libraryKey));
}

function checkCurrent(list: Entry[], previous: Entry) {
  const index = list.findIndex((item) => item.id === previous.id);
  if (index < 0 || JSON.stringify(list[index]) !== JSON.stringify(previous))
    throw new Error(
      "Este diseño cambió en otra pestaña. Vuelve a abrirlo desde la biblioteca.",
    );
  return index;
}

export function saveEntry(value: NamedDesign, previous?: Entry): Entry {
  const list = readLibrary();
  if (!previous && list.length >= maxEntries)
    throw new Error("Hay 50 diseños guardados. Elimina uno para añadir otro.");
  const entry = {
    id: previous?.id ?? crypto.randomUUID(),
    name: designName(value.name),
    design: inspectDesign(value.design).design,
  };
  if (previous) list[checkCurrent(list, previous)] = entry;
  else list.unshift(entry);
  persist(list);
  return entry;
}

export function removeEntry(item: Entry) {
  const list = readLibrary();
  list.splice(checkCurrent(list, item), 1);
  persist(list);
}

export function duplicateEntry(item: Entry) {
  return saveEntry({
    name: item.name.slice(0, maxName - 8) + " · copia",
    design: item.design,
  });
}
