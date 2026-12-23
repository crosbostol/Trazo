import {
  useContext,
  useLayoutEffect,
  useState,
  useSyncExternalStore,
  type ReactNode,
} from "react";
import type { Design } from "./procedural/design";
import { DesignContext, ThemeContext } from "./themeContext";
import { readPreference, savePreference, type Preference } from "./preference";

const media = window.matchMedia("(prefers-reduced-motion: reduce)");
function subscribe(listener: () => void) {
  media.addEventListener("change", listener);
  document.addEventListener("visibilitychange", listener);
  return () => {
    media.removeEventListener("change", listener);
    document.removeEventListener("visibilitychange", listener);
  };
}

function motionStatus() {
  return media.matches ? "reduced" : document.hidden ? "hidden" : "active";
}

// Only the backdrop needs to re-render when the supplied geometry changes.
function DesignScope({
  children,
  preview,
}: {
  children: ReactNode;
  preview?: Design;
}) {
  const active = useContext(DesignContext);
  return (
    <DesignContext.Provider value={preview ?? active}>
      {children}
    </DesignContext.Provider>
  );
}

export default function ThemeProvider({ children }: { children: ReactNode }) {
  const [design, showDesign] = useState<Design>();
  const [saved, setSaved] = useState(readPreference);
  const [draft, preview] = useState<Preference | null>(null);
  const appearance = draft ?? saved;
  const status = useSyncExternalStore(subscribe, motionStatus);
  const motion = status === "active" && !appearance.paused;

  // Synchronize the root before the first paint, including the login screen.
  useLayoutEffect(() => {
    const root = document.documentElement;
    root.dataset.theme = appearance.palette;
    root.dataset.motion = motion ? "on" : "off";
    document
      .querySelector('meta[name="theme-color"]')
      ?.setAttribute(
        "content",
        getComputedStyle(root).getPropertyValue("--background").trim(),
      );
  }, [appearance.palette, motion]);

  function apply(value: Preference = appearance) {
    setSaved(value);
    preview(null);
    return savePreference(value);
  }

  return (
    <ThemeContext.Provider
      value={{
        appearance,
        saved,
        showDesign,
        preview,
        apply,
        motion,
        reduced: status === "reduced",
      }}
    >
      <DesignScope preview={design}>{children}</DesignScope>
    </ThemeContext.Provider>
  );
}
