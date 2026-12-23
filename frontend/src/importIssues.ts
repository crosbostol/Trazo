import { runningMetrics, walkingMetrics } from "./metrics.ts";

export type ImportIssue = {
  path: string;
  code: string;
  message: string;
  relatedPaths?: string[] | null;
  expected?: string | null;
  received?: number | null;
  column?: number;
  line?: number | null;
  byteColumn?: number | null;
  offset?: number;
};

export class ImportErrors extends Error {
  issues: ImportIssue[];
  constructor(issues: ImportIssue[]) {
    super(issues[0].message);
    this.issues = issues;
  }
}

export function parseActivity(source: string): unknown {
  try {
    return JSON.parse(source);
  } catch (error) {
    // Browsers may include the user's text in SyntaxError.message. Never display it.
    const message = (error as Error).message;
    const position = /position (\d+)(?:\s+\(line \d+ column \d+\))?$/.exec(
      message,
    );
    const lineColumn = /line (\d+) column (\d+)/.exec(message);
    const offset = position
      ? Number(position[1])
      : lineColumn
        ? lineStart(source, Number(lineColumn[1])) + Number(lineColumn[2]) - 1
        : /unexpected end/i.test(message)
          ? source.length
          : undefined;
    throw new ImportErrors([
      {
        path: "$",
        code: "invalid_json",
        message: "JSON inválido. Revisa comillas, comas y llaves.",
        offset,
      },
    ]);
  }
}

function lineStart(source: string, line: number) {
  let start = 0;
  for (let n = 1; n < line; n++) {
    start = source.indexOf("\n", start) + 1;
    if (!start) return -1;
  }
  return start;
}

// Only scan valid JSON. Match original value tokens by path, including escaped keys.
// Use an explicit stack so deeply nested payloads never overflow the call stack.
function positions(source: string, paths: Set<string>) {
  const found = new Map<string, number | undefined>();
  const stack: { path: string; index: number; array: boolean; key?: string }[] =
    [];
  const tokens = /"(?:\\[\s\S]|[^"\\])*"|[^\s{}[\],:]+|[{}[\],:]/g;
  for (const match of source.matchAll(tokens)) {
    const token = match[0];
    if (token === "}" || token === "]") {
      stack.pop();
      continue;
    }
    if (token === "," || token === ":") continue;
    const parent = stack.at(-1);
    if (parent && !parent.array && parent.key === undefined) {
      const name: string = JSON.parse(token);
      // Dots or brackets in a JSON key must not impersonate a nested path.
      parent.key = /^[a-z]+$/i.test(name) ? name.toLowerCase() : "#";
      continue;
    }
    const path = !parent
      ? ""
      : parent.array
        ? parent.path + "[" + parent.index++ + "]"
        : (parent.path ? parent.path + "." : "") + parent.key;
    if (parent) parent.key = undefined;
    if (paths.has(path))
      found.set(path, found.has(path) ? undefined : match.index);
    if (token === "{" || token === "[")
      stack.push({
        path: path === "rawpayload" || path.startsWith("#") ? "#" : path,
        index: 0,
        array: token === "[",
      });
  }
  return found;
}

export function locateIssues(source: string, issues: ImportIssue[]) {
  if (!issues.length) return [];
  const paths = new Set(
    issues.filter((i) => i.path !== "$").map((i) => i.path.toLowerCase()),
  );
  const offsets = paths.size
    ? positions(source, paths)
    : new Map<string, number>();
  // Advance one shared line cursor even for large multi-error documents.
  let line = 1;
  let startOfLine = 0;
  let nextLine = source.indexOf("\n");
  const offsetsByIssue = issues.map((issue) => {
    let offset = issue.offset ?? offsets.get(issue.path.toLowerCase());
    if (offset === undefined && issue.line && issue.byteColumn) {
      const start = lineStart(source, issue.line);
      if (start >= 0) {
        let remaining = issue.byteColumn - 1;
        offset = start;
        for (const ch of source.slice(start)) {
          if (remaining <= 0 || ch === "\n") break;
          const cp = ch.codePointAt(0)!;
          remaining -= cp < 128 ? 1 : cp < 2048 ? 2 : cp < 65536 ? 3 : 4;
          if (remaining >= 0) offset += ch.length;
        }
      }
    }
    return offset;
  });
  const result = issues.slice();
  const indices = [...issues.keys()].sort(
    (a, b) => (offsetsByIssue[a] ?? -1) - (offsetsByIssue[b] ?? -1),
  );
  for (const i of indices) {
    const offset = offsetsByIssue[i];
    if (offset === undefined || offset < 0 || offset > source.length) continue;
    while (nextLine !== -1 && nextLine < offset) {
      line++;
      startOfLine = nextLine + 1;
      nextLine = source.indexOf("\n", startOfLine);
    }
    result[i] = {
      ...issues[i],
      offset,
      line,
      column: offset - startOfLine + 1,
    };
  }
  return result;
}

const fields = new Set([
  "$",
  "date",
  "type",
  "activitySubtype",
  "durationSeconds",
  "mood",
  "energy",
  "rpe",
  "notes",
  "subjectiveNotes",
  "running",
  "walking",
  "running.laps",
  "exercises",
  ...runningMetrics.map(([name]) => "running." + name),
  ...walkingMetrics.map(([name]) => "walking." + name),
]);
function publicPath(path: string) {
  return (
    fields.has(path) ||
    /^running\.laps\[\d+\](?:\.(?:lapNumber|durationSeconds|distanceKm|averagePaceSecondsPerKm))?$/.test(
      path,
    ) ||
    /^exercises\[\d+\](?:\.(?:exerciseName|order|sets(?:\[\d+\](?:\.(?:setNumber|reps|durationSeconds|weightKg|side))?)?))?$/.test(
      path,
    )
  );
}

// Clipboard text is composed from a closed vocabulary, never response messages or received values.
const hints: Record<string, string> = {
  invalid_json: "Revisa comillas, comas y llaves.",
  invalid_date: "Usa una fecha válida AAAA-MM-DD.",
  required: "Falta un campo obligatorio.",
  invalid_enum: "Usa un valor permitido por el contrato.",
  integer_required: "Usa un entero.",
  number_required: "Usa un número o null.",
  string_required: "Usa texto.",
  array_required: "Usa una lista.",
  object_required: "Usa un objeto JSON.",
  duplicate: "El número debe ser único en su lista.",
  missing_measurement: "Indica distancia o duración positiva.",
  invalid_reps: "Usa repeticiones positivas o cero con duración positiva.",
  duration_mismatch: "Debe coincidir con la duración total.",
  running_duration_exceeds_total:
    "La suma de carrera y caminata supera la duración total.",
  lap_duration_sum: "Las duraciones de las vueltas superan el total.",
  lap_distance_sum: "Las distancias de las vueltas superan el total.",
  exceeds_limit: "El valor supera el límite del campo relacionado.",
  too_long: "El texto supera la longitud permitida.",
  not_finite: "Usa un número finito.",
  invalid_id: "Omite los identificadores generados.",
  invalid_value: "Revisa las restricciones de este campo.",
  invalid_score: "Revisa los límites de la escala.",
  invalid_duration: "Usa segundos enteros positivos.",
  wrong_activity: "El campo no corresponde al tipo de actividad.",
};

export function copySummary(issues: ImportIssue[]) {
  return [
    "Corrige el JSON anterior de Trazo.",
    ...issues.map((issue, index) => {
      const code = Object.hasOwn(hints, issue.code)
        ? issue.code
        : "invalid_value";
      const path = publicPath(issue.path) ? issue.path : "$";
      const related = issue.relatedPaths?.filter(publicPath).join(", ");
      const where = Number.isSafeInteger(issue.line)
        ? " · línea " + issue.line
        : "";
      return (
        index +
        1 +
        ". " +
        path +
        where +
        " [" +
        code +
        "] " +
        hints[code] +
        (related ? " Revisa también " + related + "." : "")
      );
    }),
    "Conserva los datos originales. No inventes información. Devuelve el JSON completo corregido.",
  ].join("\n");
}
