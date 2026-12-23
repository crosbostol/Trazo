import { generatorFor } from "./catalog";
import { memo, useId, useMemo } from "react";
import { limits, type Design } from "./design";
import { generateDesign } from "./geometry";
import "./motion.css";

export const ProceduralPattern = memo(function ProceduralPattern({
  design,
  animated = false,
  framed = false,
}: {
  design: Design;
  animated?: boolean;
  framed?: boolean;
}) {
  const prefix = useId();
  const geometry = useMemo(() => {
    try {
      return generateDesign(design);
    } catch {
      // Invalid data must never take the activity view down with it.
      return null;
    }
  }, [design]);

  if (!geometry) return null;
  // Reduce the ceiling for dense strokes, especially around intersections.
  const coverage = geometry.layers.reduce(
    (sum, layer) => sum + layer.strokeWidth * layer.copies.length,
    0,
  );
  const ceiling = Math.min(0.25, limits.opacity * Math.sqrt(32 / coverage));
  return (
    <svg
      className="ambient-pattern procedural-pattern"
      viewBox={
        framed
          ? generatorFor(design.layers[0].family).frame === "span"
            ? "115 -60 970 530"
            : "580 -110 644 644"
          : "0 0 1200 680"
      }
      fill="none"
      stroke="currentColor"
      aria-hidden="true"
    >
      {/* Composite once so crossings and two layers share the opacity ceiling. */}
      <g style={{ opacity: ceiling }}>
        {geometry.layers.map((layer, index) => {
          const id = prefix + "-curve-" + index;
          const { motion } = layer;
          return (
            <g
              key={id}
              transform={`translate(${layer.origin})`}
              opacity={layer.opacity / limits.opacity}
            >
              <defs>
                <path
                  id={id}
                  d={layer.path}
                  strokeWidth={layer.strokeWidth}
                  vectorEffect="non-scaling-stroke"
                  strokeLinejoin="round"
                />
              </defs>
              <g
                className="curve-motion"
                data-motion-kind={
                  animated && layer.opacity > 0 ? motion.kind : "still"
                }
                style={{
                  animationDuration: motion.seconds + "s",
                  animationDirection:
                    motion.direction === 1 ? "normal" : "reverse",
                }}
              >
                <g
                  transform={`rotate(${layer.rotation}) scale(${layer.scale})`}
                >
                  {layer.copies.map((transform) => (
                    <use
                      key={transform}
                      href={"#" + id}
                      transform={transform}
                    />
                  ))}
                </g>
              </g>
            </g>
          );
        })}
      </g>
    </svg>
  );
});

export default function ProceduralBackdrop({ design }: { design: Design }) {
  return (
    <div className="rhythm-backdrop" aria-hidden="true">
      <ProceduralPattern design={design} animated />
    </div>
  );
}
