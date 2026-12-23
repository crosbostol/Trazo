import type { ImportIssue } from "./importIssues";

export class ApiError extends Error {
  status: number;
  issues: ImportIssue[];
  constructor(message: string, status: number, issues: ImportIssue[] = []) {
    super(message);
    this.status = status;
    this.issues = issues;
  }
}
let csrfToken = "";
export function setCsrfToken(value: string) {
  csrfToken = value;
}
export async function api<T>(path: string, options?: RequestInit): Promise<T> {
  const response = await fetch(`/api${path}`, {
    ...options,
    credentials: "same-origin",
    headers: {
      "Content-Type": "application/json",
      ...(options?.method &&
      !["GET", "HEAD"].includes(options.method.toUpperCase())
        ? { "X-CSRF-TOKEN": csrfToken }
        : {}),
      ...options?.headers,
    },
  });
  if (!response.ok) {
    if (response.status === 401 && path !== "/auth/login")
      window.dispatchEvent(new Event("trazo-session-expired"));
    const problem = await response.json().catch(() => null);
    const errors = problem?.errors
      ? Object.entries(problem.errors)
          .map(
            ([field, messages]) =>
              `${field}: ${(messages as string[]).join(" ")}`,
          )
          .join("\n")
      : null;
    const csrf =
      response.status === 400 &&
      (problem?.code === "csrf_invalid" ||
        problem?.title ===
          "Sesión de formulario vencida o solicitud no válida. Recarga la página.");
    if (csrf) window.dispatchEvent(new Event("trazo-session-expired"));
    const messages: Record<number, string> = {
      400: csrf
        ? "La sesión del formulario venció. Comprueba la sesión y vuelve a confirmar."
        : "Revisa los datos del registro.",
      401: "Contraseña incorrecta o sesión vencida.",
      403: "No tienes permiso para realizar esta acción.",
      404: path.startsWith("/strength/progress?")
        ? "Este ejercicio no está en tu historial de fuerza."
        : "No encontramos esta actividad.",
      413: "La actividad supera el tamaño admitido. Revisa el tamaño de los detalles y del JSON.",
      415: "Envía el registro como JSON.",
      422:
        problem?.code === "analytics_limit"
          ? "Hay demasiados registros. Acorta el período o desmarca el detalle de fuerza."
          : "No se pudieron procesar los datos.",
      429: "Demasiados intentos. Espera un momento antes de volver a intentarlo.",
      503: "Servicio temporalmente no disponible. Espera antes de volver a intentarlo.",
    };
    throw new ApiError(
      (response.status === 400 && errors) ||
        (problem?.code === "storage_failure"
          ? "No se pudo confirmar el guardado en el almacenamiento."
          : messages[response.status]) ||
        "El servidor no pudo completar la solicitud.",
      response.status,
      response.status === 400 && Array.isArray(problem?.issues)
        ? problem.issues
        : [],
    );
  }
  return response.status === 204 ? (undefined as T) : response.json();
}
