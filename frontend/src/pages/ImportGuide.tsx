import { useState } from "react";
import { BookOpen, ChevronDown, Copy, ExternalLink, Link } from "lucide-react";
import { copyText } from "../clipboard";

export default function ImportGuide() {
  const [feedback, setFeedback] = useState("");
  const [manual, setManual] = useState("");
  const url = new URL("/ai-import.txt", window.location.origin).href;
  const prompt = [
    "Lee esta guía y úsala como contrato de importación de Trazo:",
    url,
    "Convierte mis capturas de Garmin Connect y mis descripciones en un registro por actividad. Conserva los valores originales y las discrepancias relevantes en rawPayload. No inventes métricas ni identificadores, ni reutilices IDs.",
    "Si no puedes acceder a la guía, pídeme su texto. Pregunta por los datos obligatorios que falten antes de generar el registro. Devuelve un solo objeto JSON completo listo para copiar y pegar, sin comentarios ni bloques de código.",
  ].join("\n");

  async function copy(text: string) {
    setManual("");
    try {
      await copyText(text);
      setFeedback(
        text === url
          ? "Enlace copiado."
          : "Instrucciones copiadas con el enlace a la guía.",
      );
    } catch {
      setFeedback(
        "No se pudo copiar. Selecciona y copia el texto manualmente.",
      );
      setManual(text);
    }
  }

  return (
    <details
      className="import-guide"
      onToggle={() => {
        setFeedback("");
        setManual("");
      }}
    >
      <summary>
        <BookOpen size={18} />
        Guía para IA
        <ChevronDown size={16} />
      </summary>
      <p>
        Para empezar un chat nuevo, pega las instrucciones y después comparte
        tus capturas. Solo se copian las reglas y el enlace público.
      </p>
      <div className="guide-actions">
        <button type="button" onClick={() => copy(prompt)}>
          <Copy size={16} />
          Copiar instrucciones
        </button>
        <button type="button" onClick={() => copy(url)}>
          <Link size={16} />
          Copiar enlace
        </button>
        <a href={url} target="_blank" rel="noopener noreferrer">
          Abrir guía
          <ExternalLink size={15} />
        </a>
      </div>
      <div role="status">{feedback}</div>
      {manual && (
        <textarea
          readOnly
          aria-label="Texto para copiar"
          value={manual}
          rows={manual === url ? 2 : 6}
          onFocus={(e) => e.currentTarget.select()}
        />
      )}
    </details>
  );
}
