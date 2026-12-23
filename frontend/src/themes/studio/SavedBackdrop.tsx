import { useCallback, useEffect, useState } from "react";
import { RhythmBackdrop } from "../../RhythmBackdrop";
import ProceduralBackdrop from "../procedural/ProceduralBackdrop";
import { readLibrary, subscribeLibrary } from "./library";

export default function SavedBackdrop({ id }: { id: string }) {
  const load = useCallback(() => {
    try {
      return readLibrary().find((item) => item.id === id)?.design;
    } catch {
      return undefined;
    }
  }, [id]);
  const [design, setDesign] = useState(load);
  useEffect(() => subscribeLibrary(() => setDesign(load())), [load]);
  return design ? <ProceduralBackdrop design={design} /> : <RhythmBackdrop />;
}
