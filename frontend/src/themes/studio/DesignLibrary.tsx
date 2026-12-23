import { useState } from "react";
import { Copy, Download, Pencil, Trash2, Upload } from "lucide-react";
import { generatorFor } from "../procedural/catalog";
import { limits } from "../procedural/design";
import { ProceduralPattern } from "../procedural/ProceduralBackdrop";
import {
  duplicateEntry,
  exportDesign,
  importDesign,
  readLibrary,
  removeEntry,
  type Entry,
  type NamedDesign,
} from "./library";

function download(entry: Entry) {
  const url = URL.createObjectURL(
    new Blob([exportDesign(entry)], { type: "application/json" }),
  );
  const link = document.createElement("a");
  link.href = url;
  link.download =
    "trazo-" + entry.name.replace(/[^\p{L}\p{N}_-]+/gu, "-") + ".json";
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export default function Library({
  active,
  edit,
  apply,
  removed,
}: {
  active: string;
  edit: (item: NamedDesign, source?: Entry) => void;
  apply: (item: Entry) => void;
  removed: (item: Entry) => void;
}) {
  const [message, setMessage] = useState("");
  const [deleting, setDeleting] = useState<string>();
  const [items, setItems] = useState(() => {
    try {
      return readLibrary();
    } catch {
      return null;
    }
  });

  async function action(run: () => void | Promise<void>) {
    try {
      setMessage("");
      await run();
    } catch (error) {
      setMessage(
        error instanceof Error
          ? error.message
          : "No se pudo completar la operación.",
      );
    }
  }

  return (
    <div className="library">
      <div className="studio-line">
        <strong>Mis diseños {items && "· " + items.length}</strong>
        <label className="file-pick">
          <Upload size={16} />
          Importar JSON
          <input
            className="sr-only"
            type="file"
            accept=".json,application/json"
            onChange={(event) => {
              const file = event.target.files?.[0];
              event.target.value = "";
              if (file)
                void action(async () => {
                  if (file.size > limits.bytes)
                    throw new Error("El archivo supera 32 KiB.");
                  edit(importDesign(await file.text()));
                });
            }}
          />
        </label>
      </div>
      {message && <p role="alert">{message}</p>}
      {!items ? (
        <p role="alert">
          No se pudo leer la biblioteca. Revisa el almacenamiento local.
        </p>
      ) : items.length === 0 ? (
        <p className="empty-library">
          Guarda tu primer diseño en el editor o importa un archivo JSON.
        </p>
      ) : (
        <div className="library-list">
          {items.map((item) => (
            <article key={item.id}>
              <div className="miniature">
                <ProceduralPattern design={item.design} framed />
              </div>
              <div className="library-info">
                <strong>{item.name}</strong>
                <small>
                  {item.design.layers
                    .map((l) => generatorFor(l.family).name)
                    .join(" + ")}
                  {item.design.layers[0].modulation ? " + onda" : ""}
                  {item.id === active ? " · Activo" : ""}
                </small>
              </div>
              {deleting === item.id ? (
                <div className="delete-design">
                  <p>
                    ¿Eliminar «{item.name}»?{" "}
                    {active === item.id &&
                      "Se recuperará el fondo de tu paleta."}
                  </p>
                  <button onClick={() => setDeleting(undefined)}>
                    Cancelar
                  </button>
                  <button
                    className="danger"
                    onClick={() =>
                      void action(() => {
                        removeEntry(item);
                        setItems(readLibrary());
                        setDeleting(undefined);
                        removed(item);
                      })
                    }
                  >
                    Confirmar eliminación
                  </button>
                </div>
              ) : (
                <div className="entry-actions">
                  <button onClick={() => apply(item)}>Aplicar</button>
                  <button
                    title="Editar"
                    aria-label={"Editar " + item.name}
                    onClick={() => edit(item, item)}
                  >
                    <Pencil size={16} />
                  </button>
                  <button
                    title="Duplicar"
                    aria-label={"Duplicar " + item.name}
                    onClick={() =>
                      void action(() => {
                        duplicateEntry(item);
                        setItems(readLibrary());
                      })
                    }
                  >
                    <Copy size={16} />
                  </button>
                  <button
                    title="Exportar JSON"
                    aria-label={"Exportar " + item.name}
                    onClick={() => void action(() => download(item))}
                  >
                    <Download size={16} />
                  </button>
                  <button
                    title="Eliminar"
                    aria-label={"Eliminar " + item.name}
                    onClick={() => setDeleting(item.id)}
                  >
                    <Trash2 size={16} />
                  </button>
                </div>
              )}
            </article>
          ))}
        </div>
      )}
    </div>
  );
}
