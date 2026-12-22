import { createContext, useContext } from "react";
import type { Preference } from "./preference";

type ThemeState = {
  appearance: Preference;
  reduced: boolean;
  motion: boolean;
  preview: (value: Preference | null) => void;
  apply: () => boolean;
};

export const ThemeContext = createContext<ThemeState | null>(null);

export function useTheme() {
  const state = useContext(ThemeContext);
  if (!state) throw new Error("Missing ThemeProvider");
  return state;
}
