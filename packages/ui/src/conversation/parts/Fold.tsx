// More of the same thing, in place. What is inside is made when it is first opened and is out of reach while it is closed.
import { useState, type ReactNode } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { cx } from "../core/hooks";
import { useWords } from "../ConversationProvider";
import "../base.css";

export function Fold({ open, id, className, children }: { open: boolean; id?: string; className?: string; children: ReactNode }) {
  const [made, setMade] = useState(open);
  if (open && !made) setMade(true);
  return <div id={id} className={cx("du-conversation-fold", className)} data-open={open || undefined} inert={!open}><div className="du-conversation-fold-in">{made && children}</div></div>;
}

/** Closes something long from where it ends, since its own line is out of sight by then. The focus goes back to that line. */
export function FoldEnd({ id, label, onTurn }: { id?: string; label?: string; onTurn: () => void }) {
  const words = useWords();
  return <button type="button" className="du-conversation-process-end" aria-expanded aria-controls={id} data-tail onClick={event => {
    const room = event.currentTarget.closest("[data-entry]") ?? event.currentTarget.closest(".du-conversation");
    onTurn();
    if (id) room?.querySelector<HTMLElement>(`[aria-controls="${CSS.escape(id)}"]:not([data-tail])`)?.focus({ preventScroll: true });
  }}><Icon name="chevronUp" size="sm" />{label ?? words.collapse}</button>;
}
