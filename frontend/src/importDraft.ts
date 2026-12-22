import { createContext } from "react";

// Scoped to the current tab and AuthProvider lifetime. Avoid rerendering the
// authenticated shell or persisting sensitive text with every keystroke.
export class ImportDraft {
  private value = "";
  read() {
    return this.value;
  }
  write(value: string) {
    this.value = value;
  }
}

export const ImportDraftContext = createContext<ImportDraft | null>(null);
