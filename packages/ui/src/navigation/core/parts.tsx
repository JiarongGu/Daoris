import { Empty } from "../../foundation/empty.tsx";
import { useEffect, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { composing } from "./keys";
import { useLabels } from "./labels";
import { useEvent } from "./react";
import "./tokens.css";
import "./parts.css";

/** Small pieces the components share among themselves. */

/** On its way, nothing here, or did not come: the three states every collection has. */
export function State({ kind, title, detail, action, compact }: {
  kind: "loading" | "empty" | "failed"; title?: ReactNode; detail?: ReactNode; action?: ReactNode; compact?: boolean;
}) {
  const labels = useLabels();
  return <Empty size={compact ? "line" : "panel"} busy={kind === "loading"} tone={kind === "failed" ? "danger" : "neutral"} icon={kind === "failed" ? "warning" : undefined}
    title={title ?? (kind === "loading" ? labels.loading : kind === "failed" ? labels.failed : labels.empty)} description={detail} actions={action} />;
}

export interface InlineEditProps {
  value: string;
  label: string;
  /** `byKey` is false when the pointer went elsewhere: the focus is then not ours to take back. */
  onCommit: (next: string, byKey: boolean) => void;
  onCancel: (byKey: boolean) => void;
  /** Says what is wrong with a name, or nothing when it will do. */
  check?: (next: string) => string | null | undefined;
  /** Selects the name without its ending, as a file name wants. */
  stem?: boolean;
}

/** A name written where it stands. Enter and leaving keep it, Escape and an empty name do not. */
export function InlineEdit({ value, label, onCommit, onCancel, check, stem }: InlineEditProps) {
  const [text, setText] = useState(value), field = useRef<HTMLInputElement>(null), done = useRef(false);
  const problem = text.trim() && text !== value ? check?.(text.trim()) : null;
  useLayoutEffect(() => {
    const own = field.current!, dot = stem ? value.lastIndexOf(".") : -1;
    done.current = false;
    own.focus({ preventScroll: true });
    own.setSelectionRange(0, dot > 0 ? dot : value.length);
    // Only what it opened with is selected.
  }, []);
  const finish = useEvent((keep: boolean, byKey: boolean) => {
    if (done.current) return;
    done.current = true;
    const next = text.trim();
    if (keep && next && next !== value && !problem) onCommit(next, byKey); else onCancel(byKey);
  });
  const press = (event: KeyboardEvent<HTMLInputElement>) => {
    event.stopPropagation();
    if (composing(event)) return;
    if (event.key === "Enter") { event.preventDefault(); if (!problem) finish(true, true); }
    if (event.key === "Escape") { event.preventDefault(); finish(false, true); }
  };
  return <span className="du-navigation-edit">
    <input ref={field} className="du-navigation-edit-field" value={text} aria-label={label} aria-invalid={!!problem || undefined} spellCheck={false}
      onChange={event => setText(event.target.value)} onKeyDown={press} onBlur={() => finish(true, false)}
      onClick={event => event.stopPropagation()} onDoubleClick={event => event.stopPropagation()} onPointerDown={event => event.stopPropagation()} />
    {problem && <span className="du-navigation-edit-problem" role="alert">{problem}</span>}
  </span>;
}

/** Words for a screen reader about something that changed without the focus moving. */
export function Announce({ children }: { children: string }) {
  const [said, setSaid] = useState("");
  // A region that is born with words in it is often not read, so they come a moment after.
  useEffect(() => { const later = setTimeout(() => setSaid(children), 60); return () => clearTimeout(later); }, [children]);
  return <span className="du-foundation-hidden" role="status" aria-live="polite">{said}</span>;
}
