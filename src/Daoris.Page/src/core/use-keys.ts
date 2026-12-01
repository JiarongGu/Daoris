import { useEffect, useMemo } from "react";
import { binding, bindingsFor, typingNow, type Binding } from "./keys.ts";
import { close, overlay, show } from "./overlay.ts";
import { toggleRail, toggleSide } from "./rail.ts";
import { go } from "./router.ts";
import { useActivities, useRow } from "./views.tsx";

/// The window's bindings as the shell now lists its places.
export function useBindings(): readonly Binding[] {
  const places = useActivities();
  return useMemo(() => bindingsFor(places), [places]);
}

/// Answers the bindings wherever the focus is: the palette and the sheet open (and close) over the window, a place binding goes there, Esc closes what floats.
export function useKeys(): void {
  const table = useBindings();
  const hasRail = useRow("strip/rail") !== undefined;   // the rail key is the strip's toggle, where the place has a rail
  useEffect(() => {
    const listen = (event: KeyboardEvent) => {
      const bound = binding(event, table, typingNow());
      if (!bound) return;
      if (bound.id === "close") { close(); return; }
      event.preventDefault();
      if (bound.go) { close(); go(bound.go); return; }
      if (bound.id === "side") { toggleSide(); return; }
      if (bound.id === "rail") { if (hasRail) toggleRail(); return; }
      const open = overlay();
      if (open?.kind === bound.id) close();
      else show(bound.id === "keys" ? { kind: "keys" } : { kind: "palette", side: false });
    };
    addEventListener("keydown", listen);
    return () => removeEventListener("keydown", listen);
  }, [table, hasRail]);
}
