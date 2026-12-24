import type { ReactNode } from "react";
import "./match.css";

/// The words around what a search found, with the match set apart by weight and ink alone.
export function Match({ before, after, children }: { before?: string; after?: string; children: ReactNode }) {
  return <span className="match">{before}<mark>{children}</mark>{after}</span>;
}
