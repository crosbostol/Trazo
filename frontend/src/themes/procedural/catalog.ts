export type Point = readonly [number, number];
export type Parameters = Record<string, number>;
export type Motion = "still" | "breathe" | "drift" | "rotate";

type Control = {
  label: string;
  min: number;
  max: number;
  step: number;
  initial: number;
};

export interface Generator {
  id: string;
  name: string;
  description: string;
  controls: Record<string, Control>;
  constraint?: (values: Parameters) => string | undefined;
  // All generators sample t in [0,1]. The frame defines how to fit and
  // offset copies, and which operation a second sine wave can perform.
  frame: "span" | "center";
  closed: boolean;
  modulation: "vertical" | "radial";
  motions: readonly Motion[];
  recommended: { lines: number; rotation: number; motion: Motion };
  weight: number;
  point: (t: number, values: Parameters) => Point;
}

const tau = Math.PI * 2;
const { sin, cos, abs } = Math;
const polar = (angle: number, r: number): Point => [
  r * cos(angle),
  r * sin(angle),
];
const control = (
  label: string,
  min: number,
  max: number,
  initial: number,
  step = 1,
): Control => ({ label, min, max, step, initial });
const centered = {
  frame: "center",
  closed: true,
  modulation: "radial",
  motions: ["still", "rotate", "breathe", "drift"],
  weight: 1,
  recommended: { lines: 7, rotation: 0, motion: "rotate" },
} as const;

const turns = control("Vueltas", 1, 6, 3, 0.25);
const lobes = control("Lóbulos", 3, 9, 5);
const reach = control("Longitud del trazo", 0.2, 2, 1.5, 0.05);
const ripple = control("Frecuencia", 1, 8, 3);
const phase = control("Desfase (°)", 0, 360, 0);
const aspect = control("Altura", 0.2, 1, 0.75, 0.05);

// An integral wheel ratio gives a closed path after one revolution.
// Inside and outside rolling circles differ in both radius and orientation.
function rolling(
  t: number,
  count: number,
  distance: number,
  outside: boolean,
): Point {
  const a = t * tau;
  const radius = outside ? count + 1 : count - 1;
  const spin = (outside ? radius : -radius) * a;
  const offset = outside ? -distance : distance;
  return [
    (radius * cos(a) + offset * cos(spin)) / (radius + distance),
    (radius * sin(a) + offset * sin(spin)) / (radius + distance),
  ];
}

function gcd(a: number, b: number): number {
  while (b !== 0) [a, b] = [b, a % b];
  return a;
}

export const generators = [
  {
    id: "sine",
    name: "Ondas",
    description: "Una cinta continua que cruza la pantalla.",
    frame: "span",
    closed: false,
    modulation: "vertical",
    motions: ["still", "drift", "breathe"],
    weight: 1,
    recommended: { lines: 10, rotation: -8, motion: "drift" },
    controls: {
      amplitude: control("Amplitud", 0.05, 1, 0.55, 0.05),
      frequency: ripple,
      phase,
    },
    point: (t, { amplitude, frequency, phase }) => [
      2 * t - 1,
      amplitude * sin(tau * (frequency * t + phase / 360)),
    ],
  },
  {
    ...centered,
    id: "archimedean",
    name: "Espiral de Arquímedes",
    description: "Vueltas separadas por una distancia constante.",
    closed: false,
    controls: { turns, core: control("Abertura central", 0, 0.6, 0.12, 0.02) },
    recommended: { lines: 4, rotation: 15, motion: "rotate" },
    point: (t, { turns, core }) =>
      polar(tau * turns * t, core + (1 - core) * t),
  },
  {
    ...centered,
    id: "logarithmic",
    name: "Espiral logarítmica",
    description: "El espacio entre vueltas crece hacia fuera.",
    closed: false,
    controls: { turns, growth: control("Apertura", 0.5, 4, 2.5, 0.1) },
    recommended: { lines: 5, rotation: -40, motion: "rotate" },
    point: (t, { turns, growth }) =>
      polar(tau * turns * t, Math.exp(growth * (t - 1))),
  },
  {
    ...centered,
    id: "lissajous",
    name: "Armonía",
    description: "Lazos de Lissajous con dos ritmos cruzados.",
    controls: {
      horizontal: control("Ciclos horizontales", 1, 7, 3),
      vertical: control("Ciclos verticales", 1, 7, 2),
      phase: control("Desfase (°)", 0, 360, 35),
    },
    constraint: ({ horizontal, vertical }) =>
      horizontal === vertical || gcd(horizontal, vertical) !== 1
        ? "Usa ciclos distintos sin divisores comunes para evitar recorridos repetidos."
        : undefined,
    recommended: { lines: 5, rotation: -20, motion: "breathe" },
    point: (t, { horizontal, vertical, phase }) => [
      sin(tau * (horizontal * t + phase / 360)),
      sin(tau * vertical * t),
    ],
  },
  {
    ...centered,
    id: "rose",
    name: "Pétalos",
    description: "Una rosa polar con pétalos que vuelven al centro.",
    controls: { frequency: control("Frecuencia radial", 2, 6, 5) },
    point: (t, { frequency }) => {
      // Odd frequencies retrace the same petals after half a turn.
      const a = t * (frequency % 2 ? Math.PI : tau);
      return polar(a, cos(frequency * a));
    },
  },
  {
    ...centered,
    id: "cardioid",
    name: "Cardioide",
    description: "Un contorno redondo con una hendidura.",
    controls: { aspect },
    recommended: { lines: 9, rotation: 90, motion: "breathe" },
    point: (t, { aspect }) => {
      const a = t * tau;
      const [x, y] = polar(a, (1 - cos(a)) / 2);
      return [x + 0.44, y * aspect];
    },
  },
  {
    ...centered,
    id: "lemniscate",
    name: "Infinito",
    description: "Dos bucles de una lemniscata de Gerono.",
    controls: { aspect },
    recommended: { lines: 9, rotation: -25, motion: "breathe" },
    point: (t, { aspect }) => [cos(tau * t), aspect * sin(2 * tau * t)],
  },
  {
    ...centered,
    id: "epicycloid",
    name: "Epicicloide",
    description: "Arcos exteriores unidos por puntas interiores.",
    controls: { lobes },
    point: (t, { lobes }) => rolling(t, lobes, 1, true),
  },
  {
    ...centered,
    id: "hypocycloid",
    name: "Hipocicloide",
    description: "Puntas exteriores unidas por arcos cóncavos.",
    controls: { lobes },
    point: (t, { lobes }) => rolling(t, lobes, 1, false),
  },
  {
    ...centered,
    id: "hypotrochoid",
    name: "Hipotrocoide",
    description: "Un trazo interior que puede formar lazos.",
    controls: { lobes, reach },
    point: (t, { lobes, reach }) => rolling(t, lobes, reach, false),
  },
  {
    ...centered,
    id: "epitrochoid",
    name: "Epitrocoide",
    description: "Pequeños bucles en el borde de una rueda.",
    controls: { lobes, reach },
    point: (t, { lobes, reach }) => rolling(t, lobes, reach, true),
  },
  {
    ...centered,
    id: "gielis",
    name: "Superforma",
    description:
      "Superfórmula de Gielis con simetría regular y bordes ajustables.",
    controls: {
      symmetry: control("Simetría", 3, 10, 6),
      exponent: control("Curvatura", 1, 6, 4, 0.1),
    },
    weight: 2,
    // Symmetric a=b=1 and n1=n2=n3 keep the denominator strictly positive.
    point: (t, { symmetry, exponent }) => {
      const angle = tau * t;
      const u = (symmetry * angle) / 4;
      const r =
        (abs(cos(u)) ** exponent + abs(sin(u)) ** exponent) ** (-1 / exponent);
      return polar(angle, r);
    },
  },
] as const satisfies readonly Generator[];

export type FamilyId = (typeof generators)[number]["id"];

export function generatorFor(id: unknown): Generator {
  const generator = generators.find((item) => item.id === id);
  if (!generator) throw new Error("Familia desconocida.");
  return generator;
}

export function initialParameters(id: FamilyId): Parameters {
  return Object.fromEntries(
    Object.entries(generatorFor(id).controls).map(([key, control]) => [
      key,
      control.initial,
    ]),
  );
}
