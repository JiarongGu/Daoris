import { useLayoutEffect, useRef, type ReactNode } from "react";
import { composing } from "../core/keys.ts";
import "./palette.css";

/// A panel over the window for one short errand. The platform keeps the focus inside it, closes it on Escape or a press beside it, and gives the
/// focus back to what had it.
export function Palette({ label, close, children }: { label: string; close: () => void; children: ReactNode }) {
  const dialog = useRef<HTMLDialogElement>(null);
  useLayoutEffect(() => {
    const panel = dialog.current!;
    panel.showModal();
    return () => panel.close();
  }, []);
  return <dialog ref={dialog} className="palette" aria-label={label}
    onCancel={event => { event.preventDefault(); close(); }}
    onKeyDown={event => {
      if (event.key !== "Escape") return;
      // A search field would spend the first Escape on its own text, and what lies under the panel would act on it too.
      event.stopPropagation();
      if (composing(event)) return;
      event.preventDefault();
      close();
    }}
    onPointerDown={event => { if (event.target === event.currentTarget) close(); }}>{children}</dialog>;
}
