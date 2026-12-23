import {
  ImportErrors,
  parseActivity,
  type ImportIssue,
} from "./importIssues.ts";
// The input is the existing POST /api/activities contract. Parsed values are for
// local checks/preview only; the request body always comes from the source text.
export function field(object: unknown, name: string): unknown {
  if (!object || typeof object !== "object" || Array.isArray(object))
    return undefined;
  const matches = Object.entries(object).filter(
    ([key]) => key.toLowerCase() === name.toLowerCase(),
  );
  return matches.at(-1)?.[1];
}

export function validateActivityJson(source: string): Record<string, unknown> {
  const value = parseActivity(source);
  function object(x: unknown): x is Record<string, unknown> {
    return !!x && typeof x === "object" && !Array.isArray(x);
  }
  if (!object(value))
    throw new ImportErrors([
      {
        path: "$",
        code: "object_required",
        message:
          "Pega una actividad como objeto JSON, no una lista ni un valor aislado.",
      },
    ]);
  const issues: ImportIssue[] = [];
  function add(path: string, code: string, message: string, received?: number) {
    if (issues.length < 50) issues.push({ path, code, message, received });
  }
  const date = field(value, "date");
  if (
    typeof date !== "string" ||
    !/^\d{4}-\d{2}-\d{2}$/.test(date) ||
    date.startsWith("0000") ||
    !Number.isFinite(Date.parse(`${date}T12:00:00Z`)) ||
    new Date(`${date}T12:00:00Z`).toISOString().slice(0, 10) !== date
  )
    add(
      "date",
      date === undefined ? "required" : "invalid_date",
      "Usa una fecha válida con formato AAAA-MM-DD.",
    );
  const rawType = field(value, "type");
  const type = typeof rawType === "string" ? rawType.toLowerCase() : "";
  if (
    !["running", "strength", "walking", "cycling", "hiking", "other"].includes(
      type,
    )
  )
    add(
      "type",
      rawType === undefined ? "required" : "invalid_enum",
      "Usa Running, Strength, Walking, Cycling, Hiking u Other.",
    );
  const subtype = field(value, "activitySubtype");
  if (
    subtype != null &&
    (type !== "other" ||
      typeof subtype !== "string" ||
      !subtype.trim() ||
      subtype.length > 200 ||
      subtype.includes("\0"))
  )
    add(
      "activitySubtype",
      "invalid_value",
      "Solo Other admite subtipo. Usa hasta 200 caracteres sin caracteres nulos ni solo espacios.",
    );
  const seconds = field(value, "durationSeconds");
  if (
    typeof seconds !== "number" ||
    !Number.isInteger(seconds) ||
    seconds <= 0 ||
    seconds > 2147483647
  )
    add(
      "durationSeconds",
      seconds === undefined ? "required" : "invalid_duration",
      "Usa una duración entera positiva en segundos.",
      typeof seconds === "number" && Number.isFinite(seconds)
        ? seconds
        : undefined,
    );
  for (const [key, max] of [
    ["mood", 5],
    ["energy", 5],
    ["rpe", 10],
  ] as const) {
    const score = field(value, key);
    if (
      score != null &&
      (typeof score !== "number" ||
        !Number.isInteger(score) ||
        score < 1 ||
        score > max)
    )
      add(key, "invalid_score", "Usa un entero de 1 a " + max + " o null.");
  }
  for (const key of ["notes", "subjectiveNotes"]) {
    const text = field(value, key);
    if (
      text != null &&
      (typeof text !== "string" || text.length > 10000 || text.includes("\0"))
    )
      add(
        key,
        "invalid_value",
        "Usa texto de hasta 10.000 caracteres sin caracteres nulos, o null.",
      );
  }
  for (const key of ["running", "walking"]) {
    const details = field(value, key);
    if (type === key && !object(details))
      add(
        key,
        "object_required",
        "Incluye un objeto " + key + ", aunque sea {}.",
      );
    if (type !== key && details != null)
      add(
        key,
        "wrong_activity",
        "Este bloque no corresponde al tipo de actividad.",
      );
  }
  // Keep domain validation on the server. Check common nested copy/paste mistakes here.
  function checkDuration(item: unknown, path: string) {
    const duration = field(item, "durationSeconds");
    if (
      typeof duration === "number" &&
      (!Number.isInteger(duration) || duration <= 0 || duration > 2147483647)
    )
      add(
        path + ".durationSeconds",
        "invalid_duration",
        "Usa segundos enteros positivos o null.",
        Number.isFinite(duration) ? duration : undefined,
      );
  }
  const laps = field(field(value, "running"), "laps");
  if (laps !== undefined && !Array.isArray(laps))
    add(
      "running.laps",
      "array_required",
      "Usa una lista de vueltas u omite el campo.",
    );
  if (Array.isArray(laps))
    for (const [i, lap] of laps.entries()) {
      if (issues.length >= 50) break;
      const path = "running.laps[" + i + "]";
      if (!object(lap)) add(path, "object_required", "Se esperaba una vuelta.");
      else checkDuration(lap, path);
    }
  const exercises = field(value, "exercises");
  if (type === "strength") {
    if (!Array.isArray(exercises) || !exercises.length)
      add("exercises", "required", "Añade al menos un ejercicio con sets.");
    else
      for (const [i, exercise] of exercises.entries()) {
        if (issues.length >= 50) break;
        const path = "exercises[" + i + "]";
        if (!object(exercise)) {
          add(path, "object_required", "Se esperaba un ejercicio.");
          continue;
        }
        const name = field(exercise, "exerciseName");
        const sets = field(exercise, "sets");
        if (typeof name !== "string" || !name.trim())
          add(
            path + ".exerciseName",
            "required",
            "Indica el nombre del ejercicio.",
          );
        if (!Array.isArray(sets) || !sets.length)
          add(path + ".sets", "required", "Añade al menos un set.");
        else
          for (const [j, set] of sets.entries()) {
            if (issues.length >= 50) break;
            const item = path + ".sets[" + j + "]";
            if (!object(set))
              add(item, "object_required", "Se esperaba un set.");
            else checkDuration(set, item);
          }
      }
  } else if (
    exercises != null &&
    (!Array.isArray(exercises) || exercises.length)
  )
    add("exercises", "wrong_activity", "Solo Strength admite ejercicios.");
  if (issues.length) throw new ImportErrors(issues);
  return value;
}

function tokens(source: string) {
  parseActivity(source); // Syntax only. Do not stringify the parsed result.
  return [
    ...source.matchAll(/"(?:\\[\s\S]|[^"\\])*"|[^\s{}[\],:]+|[{}[\],:]/g),
  ];
}

export function formatActivityJson(source: string): string {
  let depth = 0;
  const parts = tokens(source);
  return parts
    .map((match, index) => {
      const token = match[0];
      const previous = parts[index - 1]?.[0];
      const next = parts[index + 1]?.[0];
      if (token === "{" || token === "[") {
        depth++;
        return (
          token +
          (next === "}" || next === "]" ? "" : `\n${"  ".repeat(depth)}`)
        );
      }
      if (token === "}" || token === "]") {
        depth--;
        return (
          (previous === "{" || previous === "["
            ? ""
            : `\n${"  ".repeat(depth)}`) + token
        );
      }
      if (token === ",") return `,\n${"  ".repeat(depth)}`;
      if (token === ":") return ": ";
      return token;
    })
    .join("");
}

// Edit only these scalar top-level fields. Nested rawPayload tokens are never
// parsed into new numbers or touched, including strings with braces/escapes.
export function updateSubjective(
  source: string,
  name: string,
  value: number | string | null,
): string {
  if (!["mood", "energy", "rpe", "subjectiveNotes"].includes(name))
    throw new Error("Campo no editable.");
  validateActivityJson(source);
  const parts = tokens(source);
  const replacements: { start: number; end: number }[] = [];
  let depth = 0;
  parts.forEach((match, index) => {
    const token = match[0];
    if (
      depth === 1 &&
      token.startsWith('"') &&
      parts[index + 1]?.[0] === ":" &&
      JSON.parse(token).toLowerCase() === name.toLowerCase()
    ) {
      const start = parts[index + 2];
      let endIndex = index + 2;
      if (start[0] === "{" || start[0] === "[") {
        let nested = 1;
        while (nested > 0) {
          const next = parts[++endIndex][0];
          if (next === "{" || next === "[") nested++;
          if (next === "}" || next === "]") nested--;
        }
      }
      const end = parts[endIndex];
      replacements.push({
        start: start.index!,
        end: end.index! + end[0].length,
      });
    }
    if (token === "{" || token === "[") depth++;
    if (token === "}" || token === "]") depth--;
  });
  const literal = JSON.stringify(value);
  if (!replacements.length) {
    const end = parts.at(-1)!.index!;
    return (
      source.slice(0, end) +
      `, ${JSON.stringify(name)}: ${literal}` +
      source.slice(end)
    );
  }
  return replacements
    .reverse()
    .reduce(
      (text, span) =>
        text.slice(0, span.start) + literal + text.slice(span.end),
      source,
    );
}
