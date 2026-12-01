import type { ReactNode } from "react";
import "./disclosure.css";

/// A summary line that opens in place to what it summarises; the browser keeps the open state, so it holds with the row.
export function Disclosure({ summary, children, open = false }: { summary: ReactNode; children: ReactNode; open?: boolean }) {
  return <details className="disclosure" open={open}><summary>{summary}</summary><div className="disclosed">{children}</div></details>;
}
