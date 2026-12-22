export const themes = [
  { id: "ritmo", name: "Ritmo", color: "Verde" },
  { id: "marea", name: "Marea", color: "Azul" },
  { id: "orbita", name: "Órbita", color: "Morado" },
  { id: "pulso", name: "Pulso", color: "Rojo" },
  { id: "impulso", name: "Impulso", color: "Naranjo" },
  { id: "alba", name: "Alba", color: "Amarillo" },
] as const;

export type ThemeId = (typeof themes)[number]["id"];
export type Preference = { theme: ThemeId; paused: boolean };
export const defaultPreference: Preference = { theme: "ritmo", paused: false };
const key = "trazo.appearance.v1";

export function readPreference(): Preference {
  try {
    const saved = JSON.parse(localStorage.getItem(key) ?? "null");
    const theme = themes.find(({ id }) => id === saved?.theme);
    if (theme && typeof saved.paused === "boolean") {
      return { theme: theme.id, paused: saved.paused };
    }
  } catch {
    // Storage can be unavailable or contain invalid JSON.
  }
  return defaultPreference;
}

export function savePreference({ theme, paused }: Preference) {
  try {
    localStorage.setItem(key, JSON.stringify({ theme, paused }));
    return true;
  } catch {
    return false;
  }
}
