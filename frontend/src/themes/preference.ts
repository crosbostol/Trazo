export const designIdPattern = /^[a-f\d]{8}-(?:[a-f\d]{4}-){3}[a-f\d]{12}$/i;
export const presets = [
  { id: "ritmo", name: "Ritmo", color: "Verde" },
  { id: "marea", name: "Marea", color: "Azul" },
  { id: "orbita", name: "Órbita", color: "Morado" },
  { id: "pulso", name: "Pulso", color: "Rojo" },
  { id: "impulso", name: "Impulso", color: "Naranjo" },
  { id: "alba", name: "Alba", color: "Amarillo" },
] as const;

// The six original presets pair a palette and a background with the same ID.
export type PresetId = (typeof presets)[number]["id"];
export type Preference = {
  version: 2;
  palette: PresetId;
  background: { kind: "preset"; id: PresetId } | { kind: "custom"; id: string };
  paused: boolean;
};

export function presetPreference(id: PresetId, paused: boolean): Preference {
  return {
    version: 2,
    palette: id,
    background: { kind: "preset", id },
    paused,
  };
}

const key = "trazo.appearance.v2";
const legacyKey = "trazo.appearance.v1";

function isPreset(value: unknown): value is PresetId {
  return presets.some(({ id }) => id === value);
}

function readStored(key: string) {
  try {
    return JSON.parse(localStorage.getItem(key) ?? "null");
  } catch {
    return null;
  }
}

export function readPreference(): Preference {
  const saved = readStored(key);
  if (
    saved?.version === 2 &&
    isPreset(saved.palette) &&
    saved.background?.kind === "custom" &&
    typeof saved.background.id === "string" &&
    designIdPattern.test(saved.background.id) &&
    typeof saved.paused === "boolean"
  ) {
    return {
      version: 2,
      palette: saved.palette,
      background: { kind: "custom", id: saved.background.id },
      paused: saved.paused,
    };
  }
  if (
    saved?.version === 2 &&
    isPreset(saved.palette) &&
    saved.background?.kind === "preset" &&
    isPreset(saved.background.id) &&
    typeof saved.paused === "boolean"
  ) {
    return {
      version: 2,
      palette: saved.palette,
      background: { kind: "preset", id: saved.background.id },
      paused: saved.paused,
    };
  }
  // Migrate in memory. Only Apply writes v2, so a preview cannot replace v1.
  const legacy = readStored(legacyKey);
  if (isPreset(legacy?.theme) && typeof legacy.paused === "boolean") {
    return presetPreference(legacy.theme, legacy.paused);
  }
  return presetPreference("ritmo", false);
}

export function savePreference({ palette, background, paused }: Preference) {
  try {
    const value: Preference = {
      version: 2,
      palette,
      background:
        background.kind === "custom"
          ? { kind: "custom", id: background.id }
          : { kind: "preset", id: background.id },
      paused,
    };
    localStorage.setItem(key, JSON.stringify(value));
    return true;
  } catch {
    return false;
  }
}
