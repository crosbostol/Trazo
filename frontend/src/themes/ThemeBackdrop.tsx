import { lazy, Suspense, useContext } from "react";
import { RhythmBackdrop } from "../RhythmBackdrop";
import { DesignContext, useTheme } from "./themeContext";
import type { PresetId } from "./preference";
import "./backdrop.css";

const ProceduralBackdrop = lazy(
  () => import("./procedural/ProceduralBackdrop"),
);

const SavedBackdrop = lazy(() => import("./studio/SavedBackdrop"));
function Pattern({ id }: { id: Exclude<PresetId, "ritmo"> }) {
  switch (id) {
    case "marea":
      return (
        <g className="tide">
          {Array.from({ length: 13 }, (_, i) => (
            <path
              key={i}
              d={`M-100 ${180 + i * 30} C440 510 600 ${30 - i * 7} 900 ${150 + i * 11} S1220 ${210 - i * 27} 1470 180`}
            />
          ))}
        </g>
      );
    case "orbita":
      return (
        <g className="spiral">
          {Array.from({ length: 14 }, (_, i) => (
            <ellipse
              key={i}
              cx="950"
              cy="130"
              rx={190 + i * 20}
              ry={75 + i * 6}
              transform={`rotate(${i * 7 - 70} 950 130)`}
            />
          ))}
          <circle cx="760" cy="130" r="4" fill="currentColor" />
          <circle cx="1140" cy="130" r="3" fill="currentColor" />
        </g>
      );
    case "pulso":
      return (
        <g className="pulse">
          {Array.from({ length: 5 }, (_, i) => (
            <g key={i} opacity={1 - i * 0.14}>
              <circle cx="958" cy="165" r={64 + i * 80} />
              <circle cx="958" cy="165" r={74 + i * 80} strokeDasharray="2 8" />
            </g>
          ))}
        </g>
      );
    case "impulso":
      return (
        <g className="rise">
          {Array.from({ length: 14 }, (_, i) => (
            <path
              key={i}
              transform={`translate(${i * 38} 0)`}
              d="M-60 675 Q540 345 830 -120"
              strokeWidth={i % 5 === 0 ? 2.5 : 1}
            />
          ))}
        </g>
      );
    case "alba":
      return (
        <g className="dawn">
          {Array.from({ length: 8 }, (_, i) => (
            <circle
              key={i}
              cx="944"
              cy="355"
              r={145 + i * 32}
              opacity={1 - i * 0.1}
            />
          ))}
          {Array.from({ length: 36 }, (_, i) => (
            <path
              key={i}
              d="M944 215 V225"
              transform={`rotate(${i * 5} 944 355)`}
            />
          ))}
        </g>
      );
  }
}

export default function ThemeBackdrop() {
  const design = useContext(DesignContext);
  const { background } = useTheme().appearance;
  if (design)
    return (
      <Suspense fallback={null}>
        <ProceduralBackdrop design={design} />
      </Suspense>
    );
  if (background.kind === "custom")
    return (
      <Suspense fallback={null}>
        <SavedBackdrop key={background.id} id={background.id} />
      </Suspense>
    );
  const { id } = background;
  if (id === "ritmo") return <RhythmBackdrop />;
  return (
    <div className="rhythm-backdrop" key={id} aria-hidden="true">
      <svg
        className="ambient-pattern"
        viewBox="0 0 1200 680"
        fill="none"
        stroke="currentColor"
      >
        <Pattern id={id} />
      </svg>
    </div>
  );
}
