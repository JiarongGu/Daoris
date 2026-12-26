import { Empty } from "../../foundation/Empty.tsx";
import { useEffect, useState, type ReactNode } from "react";
import { useLabels } from "./labels";
import "./tokens.css";
import "./parts.css";

/** Small pieces the components share among themselves. */

/** On its way, nothing here, or did not come: the three states every collection has. */
export function State({ kind, title, description, actions, compact }: {
  kind: "loading" | "empty" | "failed"; title?: ReactNode; description?: ReactNode; actions?: ReactNode; compact?: boolean;
}) {
  const labels = useLabels();
  return <Empty layout={compact ? "line" : "panel"} busy={kind === "loading"} tone={kind === "failed" ? "danger" : "neutral"} icon={kind === "failed" ? "warning" : undefined}
    title={title ?? (kind === "loading" ? labels.loading : kind === "failed" ? labels.failed : labels.empty)} description={description} actions={actions} />;
}

/** Words for a screen reader about something that changed without the focus moving. */
export function Announce({ children }: { children: string }) {
  const [said, setSaid] = useState("");
  // A region that is born with words in it is often not read, so they come a moment after.
  useEffect(() => { const later = setTimeout(() => setSaid(children), 60); return () => clearTimeout(later); }, [children]);
  return <span className="du-foundation-hidden" role="status" aria-live="polite">{said}</span>;
}
