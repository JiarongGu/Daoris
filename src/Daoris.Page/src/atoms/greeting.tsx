import type { ReactNode } from "react";
import "./greeting.css";

/// The question a new conversation starts from, with the face of whoever it is with.
export function Greeting({ mark, stacked, children }: { mark?: ReactNode; stacked?: boolean; children: ReactNode }) {
  return <h1 className="greeting">{mark && <span className="greeting-mark" data-stacked={stacked || undefined}>{mark}</span>}{children}</h1>;
}
