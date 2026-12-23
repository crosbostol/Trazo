import { createContext, useContext } from "react";
import type { Design } from "./procedural/design";
import type { Preference } from "./preference";

type ThemeState = {
  appearance: Preference;
  reduced: boolean;
  motion: boolean;
  preview: (value: Preference | null) => void;
  apply: (value?: Preference) => boolean;
  showDesign: (value: Design | undefined) => void;
  saved: Preference;
};

// Isolate high-frequency geometry changes from the charts and the dashboard.
export const DesignContext = createContext<Design | undefined>(undefined);
export const ThemeContext = createContext<ThemeState | null>(null);

export function useTheme() {
  const state = useContext(ThemeContext);
  if (!state) throw new Error("Missing ThemeProvider");
  return state;
}
